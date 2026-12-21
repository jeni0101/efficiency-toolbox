using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.Core;
using Forms = System.Windows.Forms;

namespace Toolbox.Dieline
{
    public sealed class DielineView : UserControl
    {
        private const double NarrowBreakpoint = 780.0;

        // Distinct vector layer ink colors on crisp white-paper sheet
        private static readonly Brush CutBrush = FreezeBrush("#D93025");
        private static readonly Brush CreaseBrush = FreezeBrush("#2563EB");
        private static readonly Brush PerfBrush = FreezeBrush("#D97706");
        private static readonly Brush GlueBrush = FreezeBrush("#059669");
        private static readonly Brush GlueFillBrush = FreezeBrush("#1E059669");
        private static readonly Brush ReverseCreaseBrush = FreezeBrush("#9333EA");
        private static readonly Brush DimLineBrush = FreezeBrush("#64748B");
        private static readonly Brush DimTextBrush = FreezeBrush("#334155");
        private static readonly Brush PartCalloutLineBrush = FreezeBrush("#0D9488");
        private static readonly Brush PartCalloutTextBrush = FreezeBrush("#0F766E");
        private static readonly Brush PartCalloutPillBg = FreezeBrush("#EBFBF6");
        private static readonly Brush PartCalloutPillBorder = FreezeBrush("#99E6D0");
        private static readonly Brush HighlightFillBrush = FreezeBrush("#33F59E0B");
        private static readonly Brush HighlightStrokeBrush = FreezeBrush("#F59E0B");
        private static readonly Brush HighlightPillBg = FreezeBrush("#D97706");
        private static readonly Brush PaperBorderBrush = FreezeBrush("#D6DCE5");
        private static readonly Brush ThumbCutLightBrush = FreezeBrush("#1E293B");
        private static readonly Brush ThumbCutDarkBrush = FreezeBrush("#E2E8F0");
        private static readonly Brush ThumbCreaseBrush = FreezeBrush("#5B8DEF");
        private static readonly Brush StarActiveBrush = FreezeBrush("#F59E0B");

        private static readonly DoubleCollection CreaseDash = FreezeDash(5.0, 3.0);
        private static readonly DoubleCollection PerfDash = FreezeDash(2.5, 2.0);
        private static readonly DoubleCollection GlueDash = FreezeDash(3.5, 2.5);
        private static readonly DoubleCollection ReverseCreaseDash = FreezeDash(4.0, 2.5);
        private static readonly DoubleCollection LegendDash = FreezeDash(3.0, 2.0);

        // Shared vector geometry thumbnail cache across tabs (pure frozen DrawingImage — zero thread/memory bloat)
        private static readonly object ThumbCacheSync = new object();
        private static readonly Dictionary<string, DrawingImage> SharedThumbCache = new Dictionary<string, DrawingImage>(StringComparer.Ordinal);

        private readonly DielineSession _session;
        private readonly UserControl _root;
        private readonly Dictionary<string, TextBox> _dynamicFields = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Button> _libraryCategoryBtns = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly Dictionary<string, Button> _libraryScopeBtns = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly DispatcherTimer _debounceTimer;
        private readonly DispatcherTimer _librarySearchTimer;
        private readonly DispatcherTimer _highlightPulseTimer;
        private readonly InlineBanner _banner;

        // Core XAML elements
        private ColumnDefinition _rightPanelCol;
        private Border _rightPanel;
        private Border _drawerBackdrop;
        private Button _toggleParamsBtn;
        private Button _closeDrawerBtn;
        private Button _collapsedExportBtn;

        private Button _boxBadgeBtn;
        private TextBlock _boxCodeBadge;
        private TextBlock _boxNameBadge;
        private Button _quickFavoriteBtn;
        private Border _partSelectorHost;
        private StackPanel _partSelectorPanel;
        private Button _statusPillBtn;
        private Ellipse _statusDot;
        private TextBlock _topStatsText;

        private Border _bannerHost;
        private Border _viewport;
        private Canvas _paperCanvas;
        private ContentControl _emptyStateHost;
        private Border _dropOverlay;

        private Button _zoomOutBtn;
        private Button _zoomResetBtn;
        private TextBlock _zoomLabel;
        private Button _zoomInBtn;
        private Button _fitBtn;
        private ToggleButton _dimsToggleBtn;
        private ToggleButton _partLabelsToggleBtn;
        private StackPanel _legendHost;
        private TextBlock _bottomMetaText;

        private RadioButton _tabBox;
        private RadioButton _tabParams;
        private RadioButton _tabCraft;
        private RadioButton _tabExport;
        private StackPanel _panelBox;
        private StackPanel _panelParams;
        private StackPanel _panelCraft;
        private StackPanel _panelExport;
        private ScrollViewer _paramsScroll;

        // Box tab elements
        private TextBlock _boxCardTitle;
        private TextBlock _boxCardCode;
        private TextBlock _boxCardGroup;
        private TextBlock _boxCardHint;
        private Button _openLibraryBtn;
        private Button _loadSampleBtn;
        private CheckBox _keepDimsSwitch;
        private WrapPanel _quickCategoryChips;
        private StackPanel _quickBoxShortcuts;
        private Button _viewFavoritesLibBtn;
        private Button _saveTemplateBtn;
        private Button _manageTemplatesBtn;
        private Button _importJsonBtn;
        private Button _saveJsonBtn;

        // Params tab elements
        private Border _aiPrefillBadge;
        private TextBlock _aiPrefillBadgeText;
        private Button _resetParamsBtn;
        private ComboBox _basisCombo;
        private UniformGrid _sizeFieldsGrid;
        private Border _orientationSection;
        private TextBlock _orientationSummaryText;
        private TextBlock _orientationWarnText;
        private RadioButton _orientStandingBtn;
        private RadioButton _orientLandscapeBtn;
        private RadioButton _orientFlatBtn;
        private string _dismissedOrientationBannerKey = "";
        private ComboBox _stockCombo;
        private TextBox _boardBox;
        private StackPanel _commonDetailsSection;
        private UniformGrid _commonDetailsGrid;
        private Border _cartonLayoutSection;
        private Grid _topPanelPosRow;
        private Grid _bottomMainPosRow;
        private Grid _bottomDoubleLockRow;
        private RadioButton _topPos1Btn;
        private RadioButton _topPos3Btn;
        private RadioButton _bottomPos1Btn;
        private RadioButton _bottomPos3Btn;
        private RadioButton _doubleLockAutoBtn;
        private RadioButton _doubleLockYesBtn;
        private RadioButton _doubleLockNoBtn;
        private StackPanel _advancedDetailsSection;
        private Button _advancedToggleBtn;
        private TextBlock _advancedToggleArrow;
        private UniformGrid _advancedDetailsGrid;
        private TextBlock _paramBoxHint;

        // Craft tab elements
        private CheckBox _enableReliefToggle;
        private TextBox _reliefGapBox;
        private TextBox _slotWidthBox;
        private TextBlock _craftAutoHint;
        private CheckBox _enableReverseCreaseToggle;
        private CheckBox _layerCutToggle;
        private CheckBox _layerCreaseToggle;
        private CheckBox _layerPerfToggle;
        private CheckBox _layerGlueToggle;
        private CheckBox _layerReverseCreaseToggle;
        private StackPanel _windowSection;
        private Button _clearWindowBtn;
        private UniformGrid _windowFieldsGrid;
        private TextBlock _customLinesTitle;
        private Button _insertCustomExampleBtn;
        private TextBlock _customLinesHint;
        private TextBox _customLinesBox;
        private TextBlock _qualityCheckDetail;

        // Export tab & footer elements
        private ComboBox _exportFormatCombo;
        private CheckBox _includeCheckSvgCheck;
        private CheckBox _includeWorkOrderCheck;
        private TextBlock _exportSpecSummary;
        private Button _openLastExportBtn;
        private Button _chooseOutputDirBtn;
        private Button _saveDefaultsBtn;
        private Button _outputDirCompactBtn;
        private TextBlock _outputDirLabel;
        private TextBlock _footerSummaryText;
        private Button _exportPrimaryBtn;
        private TextBlock _exportPrimaryLabel;

        // Library overlay elements
        private Border _libraryOverlay;
        private Button _libraryBackBtn;
        private TextBlock _libraryCountText;
        private TextBox _librarySearchBox;
        private TextBlock _librarySearchPlaceholder;
        private Button _libraryClearSearchBtn;
        private CheckBox _libraryKeepDimsSwitch;
        private Button _librarySaveTemplateBtn;
        private WrapPanel _libraryFilterBar;
        private ScrollViewer _libraryScroll;
        private WrapPanel _libraryCardsPanel;
        private StackPanel _libraryEmptyPanel;
        private TextBlock _libraryEmptyTitle;
        private TextBlock _libraryEmptyHint;

        // Interactive state
        private bool _syncingUi;
        private bool _detached;
        private bool _isDragging;
        private Point _dragAnchor;
        private bool _advancedExpanded;
        private bool _narrowMode;
        private double _lastLibraryCardWidth = 176.0;
        private int _lastBuiltDesignId = -1;
        private int _lastRenderedPartCount = -1;

        public DielineSession Session { get { return _session; } }

        public DielineView(DielineSession session)
        {
            if (session == null)
                throw new ArgumentNullException("session");
            _session = session;

            UiTheme.EnsureLoaded();
            using (Stream stream = typeof(DielineView).Assembly.GetManifestResourceStream("DielineView.xaml"))
            {
                if (stream == null)
                    throw new InvalidOperationException("缺少嵌入资源 DielineView.xaml");
                _root = (UserControl)XamlReader.Load(stream);
            }
            UiTheme.ApplyTypographyToElement(_root);
            Content = _root;

            _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _debounceTimer.Tick += OnDebounceTick;

            _librarySearchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
            _librarySearchTimer.Tick += OnLibrarySearchTick;

            _highlightPulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(3500) };
            _highlightPulseTimer.Tick += delegate
            {
                _highlightPulseTimer.Stop();
                _session.ClearExpiredPulseHighlights();
                RedrawCanvas();
            };

            _banner = new InlineBanner();

            ResolveElements();
            ConfigureIcons();
            PopulateStaticControls();
            WireEvents();

            UiTheme.ThemeChanged += OnThemeChanged;
            _session.HighlightChanged += OnSessionHighlightChanged;
            if (_session.UserLibrary != null)
                _session.UserLibrary.Changed += OnUserLibraryChanged;

            ReloadFromSession(true);
            SyncActiveSegmentUi();
            SyncOutputDirUi();
            UpdateResponsiveLayout();

            if (_session.IsLibraryOpen)
            {
                OpenLibraryWithFilter(_session.LibrarySearchQuery, _session.LibraryCategory, _session.LibraryScope);
            }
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
            _collapsedExportBtn = Find<Button>("CollapsedExportBtn");

            _boxBadgeBtn = Find<Button>("BoxBadgeBtn");
            _boxCodeBadge = Find<TextBlock>("BoxCodeBadge");
            _boxNameBadge = Find<TextBlock>("BoxNameBadge");
            _quickFavoriteBtn = Find<Button>("QuickFavoriteBtn");
            _partSelectorHost = Find<Border>("PartSelectorHost");
            _partSelectorPanel = Find<StackPanel>("PartSelectorPanel");
            _statusPillBtn = Find<Button>("StatusPillBtn");
            _statusDot = Find<Ellipse>("StatusDot");
            _topStatsText = Find<TextBlock>("TopStatsText");

            _bannerHost = Find<Border>("BannerHost");
            if (_bannerHost != null) _bannerHost.Child = _banner;
            _viewport = Find<Border>("Viewport");
            _paperCanvas = Find<Canvas>("PaperCanvas");
            _emptyStateHost = Find<ContentControl>("EmptyStateHost");
            _dropOverlay = Find<Border>("DropOverlay");

            _zoomOutBtn = Find<Button>("ZoomOutBtn");
            _zoomResetBtn = Find<Button>("ZoomResetBtn");
            _zoomLabel = Find<TextBlock>("ZoomLabel");
            _zoomInBtn = Find<Button>("ZoomInBtn");
            _fitBtn = Find<Button>("FitBtn");
            _dimsToggleBtn = Find<ToggleButton>("DimsToggleBtn");
            _partLabelsToggleBtn = Find<ToggleButton>("PartLabelsToggleBtn");
            _legendHost = Find<StackPanel>("LegendHost");
            _bottomMetaText = Find<TextBlock>("BottomMetaText");

            _tabBox = Find<RadioButton>("TabBox");
            _tabParams = Find<RadioButton>("TabParams");
            _tabCraft = Find<RadioButton>("TabCraft");
            _tabExport = Find<RadioButton>("TabExport");
            _panelBox = Find<StackPanel>("PanelBox");
            _panelParams = Find<StackPanel>("PanelParams");
            _panelCraft = Find<StackPanel>("PanelCraft");
            _panelExport = Find<StackPanel>("PanelExport");
            _paramsScroll = Find<ScrollViewer>("ParamsScroll");

            _boxCardTitle = Find<TextBlock>("BoxCardTitle");
            _boxCardCode = Find<TextBlock>("BoxCardCode");
            _boxCardGroup = Find<TextBlock>("BoxCardGroup");
            _boxCardHint = Find<TextBlock>("BoxCardHint");
            _openLibraryBtn = Find<Button>("OpenLibraryBtn");
            _loadSampleBtn = Find<Button>("LoadSampleBtn");
            _keepDimsSwitch = Find<CheckBox>("KeepDimsSwitch");
            _quickCategoryChips = Find<WrapPanel>("QuickCategoryChips");
            _quickBoxShortcuts = Find<StackPanel>("QuickBoxShortcuts");
            _viewFavoritesLibBtn = Find<Button>("ViewFavoritesLibBtn");
            _saveTemplateBtn = Find<Button>("SaveTemplateBtn");
            _manageTemplatesBtn = Find<Button>("ManageTemplatesBtn");
            _importJsonBtn = Find<Button>("ImportJsonBtn");
            _saveJsonBtn = Find<Button>("SaveJsonBtn");

            _aiPrefillBadge = Find<Border>("AiPrefillBadge");
            _aiPrefillBadgeText = Find<TextBlock>("AiPrefillBadgeText");
            _resetParamsBtn = Find<Button>("ResetParamsBtn");
            _basisCombo = Find<ComboBox>("BasisCombo");
            _sizeFieldsGrid = Find<UniformGrid>("SizeFieldsGrid");
            _orientationSection = Find<Border>("OrientationSection");
            _orientationSummaryText = Find<TextBlock>("OrientationSummaryText");
            _orientationWarnText = Find<TextBlock>("OrientationWarnText");
            _orientStandingBtn = Find<RadioButton>("OrientStandingBtn");
            _orientLandscapeBtn = Find<RadioButton>("OrientLandscapeBtn");
            _orientFlatBtn = Find<RadioButton>("OrientFlatBtn");
            _stockCombo = Find<ComboBox>("StockCombo");
            _boardBox = Find<TextBox>("BoardBox");
            _commonDetailsSection = Find<StackPanel>("CommonDetailsSection");
            _commonDetailsGrid = Find<UniformGrid>("CommonDetailsGrid");
            _cartonLayoutSection = Find<Border>("CartonLayoutSection");
            _topPanelPosRow = Find<Grid>("TopPanelPosRow");
            _bottomMainPosRow = Find<Grid>("BottomMainPosRow");
            _bottomDoubleLockRow = Find<Grid>("BottomDoubleLockRow");
            _topPos1Btn = Find<RadioButton>("TopPos1Btn");
            _topPos3Btn = Find<RadioButton>("TopPos3Btn");
            _bottomPos1Btn = Find<RadioButton>("BottomPos1Btn");
            _bottomPos3Btn = Find<RadioButton>("BottomPos3Btn");
            _doubleLockAutoBtn = Find<RadioButton>("DoubleLockAutoBtn");
            _doubleLockYesBtn = Find<RadioButton>("DoubleLockYesBtn");
            _doubleLockNoBtn = Find<RadioButton>("DoubleLockNoBtn");
            _advancedDetailsSection = Find<StackPanel>("AdvancedDetailsSection");

            // Unique RadioButton group names per tab instance so multi-tab never collides!
            string gid = _session.TaskId;
            if (_tabBox != null) _tabBox.GroupName = "DielineParamTabs_" + gid;
            if (_tabParams != null) _tabParams.GroupName = "DielineParamTabs_" + gid;
            if (_tabCraft != null) _tabCraft.GroupName = "DielineParamTabs_" + gid;
            if (_tabExport != null) _tabExport.GroupName = "DielineParamTabs_" + gid;
            if (_topPos1Btn != null) _topPos1Btn.GroupName = "DielineTopPos_" + gid;
            if (_topPos3Btn != null) _topPos3Btn.GroupName = "DielineTopPos_" + gid;
            if (_bottomPos1Btn != null) _bottomPos1Btn.GroupName = "DielineBottomPos_" + gid;
            if (_bottomPos3Btn != null) _bottomPos3Btn.GroupName = "DielineBottomPos_" + gid;
            if (_doubleLockAutoBtn != null) _doubleLockAutoBtn.GroupName = "DielineDoubleLock_" + gid;
            if (_doubleLockYesBtn != null) _doubleLockYesBtn.GroupName = "DielineDoubleLock_" + gid;
            if (_doubleLockNoBtn != null) _doubleLockNoBtn.GroupName = "DielineDoubleLock_" + gid;
            if (_orientStandingBtn != null) _orientStandingBtn.GroupName = "DielineOrientation_" + gid;
            if (_orientLandscapeBtn != null) _orientLandscapeBtn.GroupName = "DielineOrientation_" + gid;
            if (_orientFlatBtn != null) _orientFlatBtn.GroupName = "DielineOrientation_" + gid;
            _advancedToggleBtn = Find<Button>("AdvancedToggleBtn");
            _advancedToggleArrow = Find<TextBlock>("AdvancedToggleArrow");
            _advancedDetailsGrid = Find<UniformGrid>("AdvancedDetailsGrid");
            _paramBoxHint = Find<TextBlock>("ParamBoxHint");

            _enableReliefToggle = Find<CheckBox>("EnableReliefToggle");
            _reliefGapBox = Find<TextBox>("ReliefGapBox");
            _slotWidthBox = Find<TextBox>("SlotWidthBox");
            _craftAutoHint = Find<TextBlock>("CraftAutoHint");
            _enableReverseCreaseToggle = Find<CheckBox>("EnableReverseCreaseToggle");
            _layerCutToggle = Find<CheckBox>("LayerCutToggle");
            _layerCreaseToggle = Find<CheckBox>("LayerCreaseToggle");
            _layerPerfToggle = Find<CheckBox>("LayerPerfToggle");
            _layerGlueToggle = Find<CheckBox>("LayerGlueToggle");
            _layerReverseCreaseToggle = Find<CheckBox>("LayerReverseCreaseToggle");
            _windowSection = Find<StackPanel>("WindowSection");
            _clearWindowBtn = Find<Button>("ClearWindowBtn");
            _windowFieldsGrid = Find<UniformGrid>("WindowFieldsGrid");
            _customLinesTitle = Find<TextBlock>("CustomLinesTitle");
            _insertCustomExampleBtn = Find<Button>("InsertCustomExampleBtn");
            _customLinesHint = Find<TextBlock>("CustomLinesHint");
            _customLinesBox = Find<TextBox>("CustomLinesBox");
            _qualityCheckDetail = Find<TextBlock>("QualityCheckDetail");

            _exportFormatCombo = Find<ComboBox>("ExportFormatCombo");
            _includeCheckSvgCheck = Find<CheckBox>("IncludeCheckSvgCheck");
            _includeWorkOrderCheck = Find<CheckBox>("IncludeWorkOrderCheck");
            _exportSpecSummary = Find<TextBlock>("ExportSpecSummary");
            _openLastExportBtn = Find<Button>("OpenLastExportBtn");
            _chooseOutputDirBtn = Find<Button>("ChooseOutputDirBtn");
            _saveDefaultsBtn = Find<Button>("SaveDefaultsBtn");
            _outputDirCompactBtn = Find<Button>("OutputDirCompactBtn");
            _outputDirLabel = Find<TextBlock>("OutputDirLabel");
            _footerSummaryText = Find<TextBlock>("FooterSummaryText");
            _exportPrimaryBtn = Find<Button>("ExportPrimaryBtn");
            _exportPrimaryLabel = Find<TextBlock>("ExportPrimaryLabel");

            _libraryOverlay = Find<Border>("LibraryOverlay");
            _libraryBackBtn = Find<Button>("LibraryBackBtn");
            _libraryCountText = Find<TextBlock>("LibraryCountText");
            _librarySearchBox = Find<TextBox>("LibrarySearchBox");
            _librarySearchPlaceholder = Find<TextBlock>("LibrarySearchPlaceholder");
            _libraryClearSearchBtn = Find<Button>("LibraryClearSearchBtn");
            _libraryKeepDimsSwitch = Find<CheckBox>("LibraryKeepDimsSwitch");
            _librarySaveTemplateBtn = Find<Button>("LibrarySaveTemplateBtn");
            _libraryFilterBar = Find<WrapPanel>("LibraryFilterBar");
            _libraryScroll = Find<ScrollViewer>("LibraryScroll");
            _libraryCardsPanel = Find<WrapPanel>("LibraryCardsPanel");
            _libraryEmptyPanel = Find<StackPanel>("LibraryEmptyPanel");
            _libraryEmptyTitle = Find<TextBlock>("LibraryEmptyTitle");
            _libraryEmptyHint = Find<TextBlock>("LibraryEmptyHint");
        }

        private void ConfigureIcons()
        {
            Border badgeIcon = Find<Border>("BoxBadgeIcon");
            if (badgeIcon != null) badgeIcon.Child = UiTheme.BuildStrokeIcon("IconGeoDieline", 14, "IconDefaultBrush");

            Border badgeChev = Find<Border>("BoxSwitchChevron");
            if (badgeChev != null) badgeChev.Child = UiTheme.BuildStrokeIcon("IconGeoChevronDown", 12, "IconMutedBrush");

            ContentControl toggleParamsIcon = Find<ContentControl>("ToggleParamsIcon");
            if (toggleParamsIcon != null) toggleParamsIcon.Content = UiTheme.BuildStrokeIcon("IconGeoPanelRight", 15, "IconDefaultBrush");

            if (_closeDrawerBtn != null)
                UiTheme.ConfigureIconButton(_closeDrawerBtn, "IconGeoClose", 13, "收起参数栏", "Esc", "IconDefaultBrush");

            if (_zoomOutBtn != null)
                UiTheme.ConfigureIconButton(_zoomOutBtn, "IconGeoMinus", 13, "缩小预览", "Ctrl+-", "IconDefaultBrush");
            if (_zoomInBtn != null)
                UiTheme.ConfigureIconButton(_zoomInBtn, "IconGeoPlus", 13, "放大预览", "Ctrl++", "IconDefaultBrush");

            ContentControl outDirIcon = Find<ContentControl>("OutputDirIcon");
            if (outDirIcon != null) outDirIcon.Content = UiTheme.BuildStrokeIcon("IconGeoFolder", 14, "IconMutedBrush");

            ContentControl expIcon = Find<ContentControl>("ExportPrimaryIcon");
            if (expIcon != null) expIcon.Content = UiTheme.BuildStrokeIcon("IconGeoDownload", 15, "PrimaryBtnFg");

            Border backIcon = Find<Border>("LibraryBackIcon");
            if (backIcon != null) backIcon.Child = UiTheme.BuildStrokeIcon("IconGeoChevronLeft", 13, "IconDefaultBrush");

            if (_libraryClearSearchBtn != null)
                UiTheme.ConfigureIconButton(_libraryClearSearchBtn, "IconGeoClose", 11, "清空搜索", null, "IconMutedBrush");

            UpdateFavoriteButtonIcon();
        }

        private void PopulateStaticControls()
        {
            if (_stockCombo != null)
            {
                _stockCombo.Items.Clear();
                for (int i = 0; i < PaperPreset.All.Length; i++)
                    _stockCombo.Items.Add(PaperPreset.All[i].DisplayLabel);
            }

            // Quick category chips inside 【盒型】 tab
            if (_quickCategoryChips != null)
            {
                _quickCategoryChips.Children.Clear();
                for (int i = 0; i < DielineCatalog.Categories.Length; i++)
                {
                    string cat = DielineCatalog.Categories[i];
                    Button chip = new Button
                    {
                        Content = cat,
                        Height = 26,
                        Padding = new Thickness(10, 0, 10, 0),
                        Margin = new Thickness(0, 0, 6, 6),
                        FontSize = 11.5
                    };
                    chip.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
                    chip.Click += delegate { OpenLibraryWithFilter("", cat, "all"); };
                    _quickCategoryChips.Children.Add(chip);
                }
            }

            if (_openLibraryBtn != null)
                _openLibraryBtn.Content = "浏览 " + DielineCatalog.Count + " 款盒型库";

            // Library filter bar: scope pills + separator + category pills
            BuildLibraryFilterBar();
        }

        private void BuildLibraryFilterBar()
        {
            if (_libraryFilterBar == null)
                return;
            _libraryFilterBar.Children.Clear();
            _libraryScopeBtns.Clear();
            _libraryCategoryBtns.Clear();

            string[][] scopes = new string[][]
            {
                new string[] { "all", "全部 (" + DielineCatalog.Count + ")" },
                new string[] { "favorites", "收藏" },
                new string[] { "recent", "最近使用" },
                new string[] { "templates", "自定义模板" }
            };

            for (int i = 0; i < scopes.Length; i++)
            {
                string key = scopes[i][0];
                string label = scopes[i][1];
                Button btn = new Button
                {
                    Content = label,
                    Height = 28,
                    Padding = new Thickness(11, 0, 11, 0),
                    Margin = new Thickness(0, 0, 6, 6),
                    FontSize = 12
                };
                btn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                btn.Click += delegate
                {
                    _session.LibraryScope = key;
                    if (key != "all")
                        _session.LibraryCategory = "";
                    UpdateLibraryFilterHighlight();
                    RefreshLibraryCards();
                };
                _libraryScopeBtns[key] = btn;
                _libraryFilterBar.Children.Add(btn);
            }

            Rectangle sep = new Rectangle
            {
                Width = 1,
                Height = 16,
                Margin = new Thickness(4, 0, 10, 6),
                VerticalAlignment = VerticalAlignment.Center
            };
            sep.SetResourceReference(Shape.FillProperty, "DividerBrush");
            _libraryFilterBar.Children.Add(sep);

            for (int i = 0; i < DielineCatalog.Categories.Length; i++)
            {
                string cat = DielineCatalog.Categories[i];
                Button btn = new Button
                {
                    Content = cat,
                    Height = 28,
                    Padding = new Thickness(10, 0, 10, 0),
                    Margin = new Thickness(0, 0, 6, 6),
                    FontSize = 12
                };
                btn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                btn.Click += delegate
                {
                    _session.LibraryScope = "all";
                    _session.LibraryCategory = string.Equals(_session.LibraryCategory, cat, StringComparison.Ordinal) ? "" : cat;
                    UpdateLibraryFilterHighlight();
                    RefreshLibraryCards();
                };
                _libraryCategoryBtns[cat] = btn;
                _libraryFilterBar.Children.Add(btn);
            }
        }

        private void WireEvents()
        {
            SizeChanged += delegate
            {
                UpdateResponsiveLayout();
                RedrawCanvas();
                if (_session.IsLibraryOpen)
                    UpdateLibraryCardWidths();
            };

            PreviewKeyDown += OnViewPreviewKeyDown;
            PreviewDragOver += OnPreviewDragOver;
            DragLeave += OnViewDragLeave;
            Drop += OnViewDrop;

            // Top bar
            if (_boxBadgeBtn != null)
                _boxBadgeBtn.Click += delegate { OpenLibraryWithFilter("", "", "all"); };
            if (_quickFavoriteBtn != null)
                _quickFavoriteBtn.Click += OnToggleFavoriteClick;
            if (_statusPillBtn != null)
                _statusPillBtn.Click += OnStatusPillClick;
            if (_toggleParamsBtn != null)
                _toggleParamsBtn.Click += delegate
                {
                    _session.IsParamsPanelOpen = !_session.IsParamsPanelOpen;
                    UpdateResponsiveLayout();
                    RedrawCanvas();
                };
            if (_closeDrawerBtn != null)
                _closeDrawerBtn.Click += delegate
                {
                    _session.IsParamsPanelOpen = false;
                    UpdateResponsiveLayout();
                };
            if (_drawerBackdrop != null)
                _drawerBackdrop.MouseLeftButtonDown += delegate
                {
                    _session.IsParamsPanelOpen = false;
                    UpdateResponsiveLayout();
                };

            // Viewport zoom & pan
            if (_viewport != null)
            {
                _viewport.SizeChanged += delegate { RedrawCanvas(); };
                _viewport.MouseWheel += OnViewportMouseWheel;
                _viewport.MouseLeftButtonDown += OnViewportMouseDown;
                _viewport.MouseMove += OnViewportMouseMove;
                _viewport.MouseLeftButtonUp += OnViewportMouseUp;
                _viewport.LostMouseCapture += delegate { _isDragging = false; };
            }

            if (_zoomOutBtn != null)
                _zoomOutBtn.Click += delegate { ApplyZoom(1.0 / 1.25, new Vector(0, 0)); };
            if (_zoomInBtn != null)
                _zoomInBtn.Click += delegate { ApplyZoom(1.25, new Vector(0, 0)); };
            if (_zoomResetBtn != null)
                _zoomResetBtn.Click += delegate { FitView(); };
            if (_fitBtn != null)
                _fitBtn.Click += delegate { FitView(); };
            if (_dimsToggleBtn != null)
                _dimsToggleBtn.Click += delegate
                {
                    _session.ShowDimensions = _dimsToggleBtn.IsChecked == true;
                    RedrawCanvas();
                };
            if (_partLabelsToggleBtn != null)
                _partLabelsToggleBtn.Click += delegate
                {
                    _session.ShowPartLabels = _partLabelsToggleBtn.IsChecked == true;
                    RedrawCanvas();
                };

            // Snap-lock / folding carton orientation toggles + live hover/click canvas highlight
            WireHighlightTrigger(_orientationSection, "BottomMainPos");
            WireHighlightTrigger(_topPanelPosRow, "TopPanelPos");
            WireHighlightTrigger(_bottomMainPosRow, "BottomMainPos");
            WireHighlightTrigger(_bottomDoubleLockRow, "BottomDoubleLock");

            if (_orientStandingBtn != null) _orientStandingBtn.Checked += delegate { ApplyTubularOrientationFromUi(0); };
            if (_orientLandscapeBtn != null) _orientLandscapeBtn.Checked += delegate { ApplyTubularOrientationFromUi(1); };
            if (_orientFlatBtn != null) _orientFlatBtn.Checked += delegate { ApplyTubularOrientationFromUi(2); };

            if (_topPos1Btn != null) _topPos1Btn.Checked += delegate { OnCartonOrientationChanged("TopPanelPos", 0); };
            if (_topPos3Btn != null) _topPos3Btn.Checked += delegate { OnCartonOrientationChanged("TopPanelPos", 1); };
            if (_bottomPos1Btn != null) _bottomPos1Btn.Checked += delegate { OnCartonOrientationChanged("BottomMainPos", 0); };
            if (_bottomPos3Btn != null) _bottomPos3Btn.Checked += delegate { OnCartonOrientationChanged("BottomMainPos", 1); };
            if (_doubleLockAutoBtn != null) _doubleLockAutoBtn.Checked += delegate { OnCartonOrientationChanged("BottomDoubleLock", 0); };
            if (_doubleLockYesBtn != null) _doubleLockYesBtn.Checked += delegate { OnCartonOrientationChanged("BottomDoubleLock", 1); };
            if (_doubleLockNoBtn != null) _doubleLockNoBtn.Checked += delegate { OnCartonOrientationChanged("BottomDoubleLock", 2); };

            // Production craft controls live canvas highlight
            WireHighlightTrigger(_enableReliefToggle, "ReliefGap");
            WireHighlightTrigger(_reliefGapBox, "ReliefGap");
            WireHighlightTrigger(_slotWidthBox, "SlotWidth");

            // 4-Segment right tabs
            if (_tabBox != null) _tabBox.Checked += delegate { SwitchSegment("box"); };
            if (_tabParams != null) _tabParams.Checked += delegate { SwitchSegment("params"); };
            if (_tabCraft != null) _tabCraft.Checked += delegate { SwitchSegment("craft"); };
            if (_tabExport != null) _tabExport.Checked += delegate { SwitchSegment("export"); };

            // Box tab actions
            if (_openLibraryBtn != null) _openLibraryBtn.Click += delegate { OpenLibraryWithFilter("", "", "all"); };
            if (_loadSampleBtn != null) _loadSampleBtn.Click += delegate { _session.ResetToSample(); };
            if (_keepDimsSwitch != null)
                _keepDimsSwitch.Click += delegate
                {
                    _session.KeepDimensionsOnSwitch = _keepDimsSwitch.IsChecked == true;
                    if (_libraryKeepDimsSwitch != null) _libraryKeepDimsSwitch.IsChecked = _session.KeepDimensionsOnSwitch;
                };
            if (_viewFavoritesLibBtn != null) _viewFavoritesLibBtn.Click += delegate { OpenLibraryWithFilter("", "", "favorites"); };
            if (_saveTemplateBtn != null) _saveTemplateBtn.Click += delegate { PromptSaveCustomTemplate(); };
            if (_manageTemplatesBtn != null) _manageTemplatesBtn.Click += delegate { OpenLibraryWithFilter("", "", "templates"); };
            if (_importJsonBtn != null) _importJsonBtn.Click += delegate { PromptImportJson(); };
            if (_saveJsonBtn != null) _saveJsonBtn.Click += delegate { PromptSaveJson(); };

            // Params tab actions
            if (_resetParamsBtn != null) _resetParamsBtn.Click += delegate { _session.ResetToSample(); };
            if (_basisCombo != null)
                _basisCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.Spec.Basis = Math.Max(0, Math.Min(2, _basisCombo.SelectedIndex));
                    _session.IsDirty = true;
                    RebuildAndRefresh(false);
                };
            if (_stockCombo != null)
                _stockCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    int idx = _stockCombo.SelectedIndex;
                    if (idx > 0 && idx < PaperPreset.All.Length)
                    {
                        _session.Spec.Board = PaperPreset.All[idx].ThicknessMm;
                        _syncingUi = true;
                        try
                        {
                            if (_boardBox != null)
                                _boardBox.Text = DielineNet.FormatMm(_session.Spec.Board);
                        }
                        finally { _syncingUi = false; }
                        _session.IsDirty = true;
                        RebuildAndRefresh(false);
                    }
                };
            if (_boardBox != null)
                _boardBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    ScheduleRebuild();
                };
            if (_advancedToggleBtn != null)
                _advancedToggleBtn.Click += delegate
                {
                    _advancedExpanded = !_advancedExpanded;
                    SyncAdvancedToggleUi();
                };

            // Craft tab actions
            if (_enableReliefToggle != null)
                _enableReliefToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Spec.EnableRelief = _enableReliefToggle.IsChecked == true;
                    _session.IsDirty = true;
                    RebuildAndRefresh(false);
                };
            if (_reliefGapBox != null)
                _reliefGapBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    ScheduleRebuild();
                };
            if (_slotWidthBox != null)
                _slotWidthBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    ScheduleRebuild();
                };
            if (_enableReverseCreaseToggle != null)
                _enableReverseCreaseToggle.Click += delegate
                {
                    if (_syncingUi) return;
                    _session.Spec.EnableReverseCrease = _enableReverseCreaseToggle.IsChecked == true;
                    if (_session.Spec.EnableReverseCrease)
                    {
                        _session.ShowReverseCreaseLayer = true;
                        if (_layerReverseCreaseToggle != null) _layerReverseCreaseToggle.IsChecked = true;
                    }
                    _session.IsDirty = true;
                    RebuildAndRefresh(false);
                };
            if (_layerCutToggle != null) _layerCutToggle.Click += delegate { _session.ShowCutLayer = _layerCutToggle.IsChecked == true; RedrawCanvas(); };
            if (_layerCreaseToggle != null) _layerCreaseToggle.Click += delegate { _session.ShowCreaseLayer = _layerCreaseToggle.IsChecked == true; RedrawCanvas(); };
            if (_layerPerfToggle != null) _layerPerfToggle.Click += delegate { _session.ShowPerfLayer = _layerPerfToggle.IsChecked == true; RedrawCanvas(); };
            if (_layerGlueToggle != null) _layerGlueToggle.Click += delegate { _session.ShowGlueLayer = _layerGlueToggle.IsChecked == true; RedrawCanvas(); };
            if (_layerReverseCreaseToggle != null) _layerReverseCreaseToggle.Click += delegate { _session.ShowReverseCreaseLayer = _layerReverseCreaseToggle.IsChecked == true; RedrawCanvas(); };
            if (_clearWindowBtn != null)
                _clearWindowBtn.Click += delegate
                {
                    _session.Spec.WinW = 0;
                    _session.Spec.WinH = 0;
                    _session.Spec.OffsetX = 0;
                    _session.Spec.OffsetY = 0;
                    SyncDynamicFieldValues();
                    RebuildAndRefresh(false);
                };
            if (_insertCustomExampleBtn != null)
                _insertCustomExampleBtn.Click += OnInsertCustomExampleClick;
            if (_customLinesBox != null)
                _customLinesBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    ScheduleRebuild();
                };

            // Export tab & footer actions
            if (_exportFormatCombo != null)
                _exportFormatCombo.SelectionChanged += delegate
                {
                    if (_syncingUi) return;
                    _session.ExportFormatIndex = _exportFormatCombo.SelectedIndex;
                    UpdateExportSummaryUi();
                };
            if (_includeCheckSvgCheck != null)
                _includeCheckSvgCheck.Click += delegate
                {
                    _session.ExportCheckSvg = _includeCheckSvgCheck.IsChecked == true;
                    UpdateExportSummaryUi();
                };
            if (_includeWorkOrderCheck != null)
                _includeWorkOrderCheck.Click += delegate
                {
                    _session.ExportWorkOrder = _includeWorkOrderCheck.IsChecked == true;
                    UpdateExportSummaryUi();
                };
            if (_openLastExportBtn != null) _openLastExportBtn.Click += delegate { OpenOutputFolder(_session.LastOutputDir); };
            if (_chooseOutputDirBtn != null) _chooseOutputDirBtn.Click += delegate { PromptChooseOutputFolder(); };
            if (_outputDirCompactBtn != null) _outputDirCompactBtn.Click += delegate { PromptChooseOutputFolder(); };
            if (_saveDefaultsBtn != null) _saveDefaultsBtn.Click += delegate { _session.SaveCurrentAsPluginDefaults(); };
            if (_exportPrimaryBtn != null) _exportPrimaryBtn.Click += delegate { RunExportFromUi(); };
            if (_collapsedExportBtn != null) _collapsedExportBtn.Click += delegate { RunExportFromUi(); };

            // Library overlay actions
            if (_libraryBackBtn != null) _libraryBackBtn.Click += delegate { CloseLibrary(); };
            if (_librarySearchBox != null)
                _librarySearchBox.TextChanged += delegate
                {
                    if (_syncingUi) return;
                    string txt = _librarySearchBox.Text ?? "";
                    _session.LibrarySearchQuery = txt;
                    UpdateLibrarySearchChrome();
                    _librarySearchTimer.Stop();
                    _librarySearchTimer.Start();
                };
            if (_libraryClearSearchBtn != null)
                _libraryClearSearchBtn.Click += delegate
                {
                    if (_librarySearchBox != null) _librarySearchBox.Text = "";
                    _session.LibrarySearchQuery = "";
                    UpdateLibrarySearchChrome();
                    RefreshLibraryCards();
                };
            if (_libraryKeepDimsSwitch != null)
                _libraryKeepDimsSwitch.Click += delegate
                {
                    _session.KeepDimensionsOnSwitch = _libraryKeepDimsSwitch.IsChecked == true;
                    if (_keepDimsSwitch != null) _keepDimsSwitch.IsChecked = _session.KeepDimensionsOnSwitch;
                };
            if (_librarySaveTemplateBtn != null)
                _librarySaveTemplateBtn.Click += delegate { PromptSaveCustomTemplate(); };
        }

        // ==================== Public / Internal Session Sync ====================

        internal void ReloadFromSession(bool resetViewport)
        {
            if (_detached) return;
            _syncingUi = true;
            try
            {
                DielineDesign design = _session.Design;
                DielineSpec spec = _session.Spec;

                if (_lastBuiltDesignId != design.Id)
                {
                    RebuildDynamicFieldsForDesign(design, spec);
                    _lastBuiltDesignId = design.Id;
                }
                else
                {
                    SyncDynamicFieldValues();
                }

                if (_basisCombo != null)
                    _basisCombo.SelectedIndex = Math.Max(0, Math.Min(2, spec.Basis));
                if (_boardBox != null)
                    _boardBox.Text = DielineNet.FormatMm(spec.Board);
                if (_stockCombo != null)
                    _stockCombo.SelectedIndex = Math.Max(0, PaperPreset.FindIndexByThickness(spec.Board));

                if (_windowSection != null)
                    _windowSection.Visibility = design.SupportsWindow ? Visibility.Visible : Visibility.Collapsed;
                if (_customLinesTitle != null)
                    _customLinesTitle.Text = design.IsOpenCanvas ? "开放画板外形与线段" : "自定义线段";
                if (_customLinesHint != null)
                    _customLinesHint.Text = design.CustomLinesHint;
                if (_customLinesBox != null && _customLinesBox.Text != (spec.Custom ?? ""))
                    _customLinesBox.Text = spec.Custom ?? "";

                if (_dimsToggleBtn != null)
                    _dimsToggleBtn.IsChecked = _session.ShowDimensions;
                if (_partLabelsToggleBtn != null)
                    _partLabelsToggleBtn.IsChecked = _session.ShowPartLabels;

                SyncCartonLayoutControls(design, spec);

                if (_enableReliefToggle != null) _enableReliefToggle.IsChecked = spec.EnableRelief;
                if (_reliefGapBox != null) _reliefGapBox.Text = DielineNet.FormatMm(spec.ReliefGap);
                if (_slotWidthBox != null) _slotWidthBox.Text = DielineNet.FormatMm(spec.SlotWidth);
                if (_enableReverseCreaseToggle != null) _enableReverseCreaseToggle.IsChecked = spec.EnableReverseCrease;
                if (_layerCutToggle != null) _layerCutToggle.IsChecked = _session.ShowCutLayer;
                if (_layerCreaseToggle != null) _layerCreaseToggle.IsChecked = _session.ShowCreaseLayer;
                if (_layerPerfToggle != null) _layerPerfToggle.IsChecked = _session.ShowPerfLayer;
                if (_layerGlueToggle != null) _layerGlueToggle.IsChecked = _session.ShowGlueLayer;
                if (_layerReverseCreaseToggle != null) _layerReverseCreaseToggle.IsChecked = _session.ShowReverseCreaseLayer;

                if (_keepDimsSwitch != null) _keepDimsSwitch.IsChecked = _session.KeepDimensionsOnSwitch;
                if (_libraryKeepDimsSwitch != null) _libraryKeepDimsSwitch.IsChecked = _session.KeepDimensionsOnSwitch;

                if (_exportFormatCombo != null)
                    _exportFormatCombo.SelectedIndex = Math.Max(0, Math.Min(3, _session.ExportFormatIndex));
                if (_includeCheckSvgCheck != null)
                    _includeCheckSvgCheck.IsChecked = _session.ExportCheckSvg;
                if (_includeWorkOrderCheck != null)
                    _includeWorkOrderCheck.IsChecked = _session.ExportWorkOrder;

                if (resetViewport)
                {
                    _session.Zoom = 1.0;
                    _session.Pan = new Vector(0, 0);
                }

                UpdateBoxMetaUi();
                UpdateAiPrefillUi();
                RebuildQuickBoxShortcuts();
            }
            finally
            {
                _syncingUi = false;
            }

            RefreshAfterBuild(true);
        }

        internal void SyncOutputDirUi()
        {
            string dir = System.IO.Path.Combine(_session.OutputRoot ?? "", "包装刀线");
            if (_outputDirLabel != null)
            {
                _outputDirLabel.Text = ShortenMiddle(dir, 36);
            }
            if (_outputDirCompactBtn != null)
            {
                _outputDirCompactBtn.ToolTip = "当前导出根目录：" + dir + "\n点击更改输出目录";
            }
            if (_openLastExportBtn != null)
            {
                _openLastExportBtn.Visibility = !string.IsNullOrWhiteSpace(_session.LastOutputDir) && Directory.Exists(_session.LastOutputDir)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        internal void SyncExportStateAfterRun(DielineExportResult result)
        {
            SyncOutputDirUi();
            UpdateExportSummaryUi();
        }

        public void OpenLibraryWithFilter(string searchQuery, string category, string scope)
        {
            _session.IsLibraryOpen = true;
            _session.LibrarySearchQuery = searchQuery ?? "";
            _session.LibraryCategory = category ?? "";
            _session.LibraryScope = string.IsNullOrWhiteSpace(scope) ? "all" : scope;

            _syncingUi = true;
            try
            {
                if (_librarySearchBox != null)
                    _librarySearchBox.Text = _session.LibrarySearchQuery;
                if (_libraryKeepDimsSwitch != null)
                    _libraryKeepDimsSwitch.IsChecked = _session.KeepDimensionsOnSwitch;
                UpdateLibrarySearchChrome();
            }
            finally { _syncingUi = false; }

            UpdateLibraryFilterHighlight();
            RefreshLibraryCards();

            if (_libraryOverlay != null)
            {
                _libraryOverlay.Visibility = Visibility.Visible;
                UiMotion.FadeIn(_libraryOverlay, 110);
            }
            if (_librarySearchBox != null)
                _librarySearchBox.Focus();
        }

        public void CloseLibrary()
        {
            _session.IsLibraryOpen = false;
            if (_libraryOverlay != null && _libraryOverlay.Visibility == Visibility.Visible)
            {
                _libraryOverlay.Visibility = Visibility.Collapsed;
            }
            RedrawCanvas();
        }

        internal void DetachFromSession()
        {
            if (_detached) return;
            _detached = true;
            _debounceTimer.Stop();
            _librarySearchTimer.Stop();
            _highlightPulseTimer.Stop();
            UiTheme.ThemeChanged -= OnThemeChanged;
            _session.HighlightChanged -= OnSessionHighlightChanged;
            if (_session.UserLibrary != null)
                _session.UserLibrary.Changed -= OnUserLibraryChanged;
        }

        internal void StartHighlightPulseTimer(int durationMs)
        {
            if (_detached) return;
            _highlightPulseTimer.Stop();
            _highlightPulseTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(500, durationMs));
            _highlightPulseTimer.Start();
            RedrawCanvas();
        }

        private void OnSessionHighlightChanged()
        {
            if (_detached) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_detached) RedrawCanvas();
            }));
        }

        private void SyncCartonLayoutControls(DielineDesign design, DielineSpec spec)
        {
            if (_cartonLayoutSection == null || design == null || spec == null)
                return;

            bool showPos = design.SupportsPanelPositions;
            bool showLockBottom = design.IsSnapLockBottom;
            _cartonLayoutSection.Visibility = (showPos || showLockBottom) ? Visibility.Visible : Visibility.Collapsed;
            if (_topPanelPosRow != null) _topPanelPosRow.Visibility = showPos ? Visibility.Visible : Visibility.Collapsed;
            if (_bottomMainPosRow != null) _bottomMainPosRow.Visibility = showLockBottom ? Visibility.Visible : Visibility.Collapsed;
            if (_bottomDoubleLockRow != null) _bottomDoubleLockRow.Visibility = showLockBottom ? Visibility.Visible : Visibility.Collapsed;

            if (_topPos1Btn != null) _topPos1Btn.IsChecked = spec.TopPanelPos != 1;
            if (_topPos3Btn != null) _topPos3Btn.IsChecked = spec.TopPanelPos == 1;
            if (_bottomPos1Btn != null) _bottomPos1Btn.IsChecked = spec.BottomMainPos != 1;
            if (_bottomPos3Btn != null) _bottomPos3Btn.IsChecked = spec.BottomMainPos == 1;
            if (_doubleLockAutoBtn != null) _doubleLockAutoBtn.IsChecked = spec.BottomDoubleLock == 0;
            if (_doubleLockYesBtn != null) _doubleLockYesBtn.IsChecked = spec.BottomDoubleLock == 1;
            if (_doubleLockNoBtn != null) _doubleLockNoBtn.IsChecked = spec.BottomDoubleLock == 2;

            SyncOrientationControls(design, spec);
        }

        private void SyncOrientationControls(DielineDesign design, DielineSpec spec)
        {
            if (_orientationSection == null || design == null || spec == null)
                return;

            bool showOrient = design.IsTubularCarton && design.SupportsHeight;
            _orientationSection.Visibility = showOrient ? Visibility.Visible : Visibility.Collapsed;
            if (!showOrient)
                return;

            bool prevSync = _syncingUi;
            _syncingUi = true;
            try
            {
                string faceTitle = design.IsLockBottomBox ? "锁底面" : "开口面";
                if (_orientationSummaryText != null)
                {
                    _orientationSummaryText.Text = faceTitle + "："
                        + DielineNet.FormatMm(spec.L) + " × " + DielineNet.FormatMm(spec.W)
                        + " · 盒高 " + DielineNet.FormatMm(spec.H) + " mm";
                }

                double sL, sW, sH, lL, lW, lH, fL, fW, fH;
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 0, out sL, out sW, out sH);
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 1, out lL, out lW, out lH);
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 2, out fL, out fW, out fH);

                if (_orientStandingBtn != null)
                    _orientStandingBtn.Content = "小底 " + DielineNet.FormatMm(sL) + "×" + DielineNet.FormatMm(sW);
                if (_orientLandscapeBtn != null)
                    _orientLandscapeBtn.Content = "窄底 " + DielineNet.FormatMm(lL) + "×" + DielineNet.FormatMm(lW);
                if (_orientFlatBtn != null)
                    _orientFlatBtn.Content = "扁底 " + DielineNet.FormatMm(fL) + "×" + DielineNet.FormatMm(fW);

                int mode = DielineSpec.DetectTubularOrientationMode(spec.L, spec.W, spec.H);
                if (_orientStandingBtn != null) _orientStandingBtn.IsChecked = (mode == 0);
                if (_orientLandscapeBtn != null) _orientLandscapeBtn.IsChecked = (mode == 1);
                if (_orientFlatBtn != null) _orientFlatBtn.IsChecked = (mode == 2);

                if (_orientationWarnText != null)
                {
                    bool flatWarn = spec.W > spec.H + 0.01;
                    _orientationWarnText.Visibility = flatWarn ? Visibility.Visible : Visibility.Collapsed;
                    if (flatWarn)
                    {
                        _orientationWarnText.Text = "当前宽 " + DielineNet.FormatMm(spec.W)
                            + " > 高 " + DielineNet.FormatMm(spec.H)
                            + "（扁底），常规" + (design.IsLockBottomBox ? "锁底盒" : "折叠盒")
                            + "建议点「小底 " + DielineNet.FormatMm(sL) + "×" + DielineNet.FormatMm(sW) + "」";
                    }
                }
            }
            finally
            {
                _syncingUi = prevSync;
            }
        }

        private void ApplyTubularOrientationFromUi(int mode)
        {
            if (_syncingUi || _session.Spec == null || _session.Design == null)
                return;

            double nL, nW, nH;
            DielineSpec.ComputeTubularOrientation(_session.Spec.L, _session.Spec.W, _session.Spec.H, mode, out nL, out nW, out nH);
            if (Math.Abs(_session.Spec.L - nL) < 0.001 && Math.Abs(_session.Spec.W - nW) < 0.001 && Math.Abs(_session.Spec.H - nH) < 0.001)
                return;

            _session.Spec.L = nL;
            _session.Spec.W = nW;
            _session.Spec.H = nH;
            _session.Zoom = 1.0;
            _session.Pan = new Vector(0, 0);
            _session.IsDirty = true;
            _dismissedOrientationBannerKey = "";

            _syncingUi = true;
            try
            {
                SyncDynamicFieldValues();
                SyncOrientationControls(_session.Design, _session.Spec);
            }
            finally
            {
                _syncingUi = false;
            }

            RebuildAndRefresh(false);
            _session.HighlightParamsTemporarily(new string[] { "BottomMainPos", "L", "W" }, 2400);
        }

        private void OnCartonOrientationChanged(string fieldKey, int value)
        {
            if (_syncingUi || _session.Spec == null)
                return;
            if (fieldKey == "TopPanelPos")
                _session.Spec.TopPanelPos = value;
            else if (fieldKey == "BottomMainPos")
                _session.Spec.BottomMainPos = value;
            else if (fieldKey == "BottomDoubleLock")
                _session.Spec.BottomDoubleLock = value;

            _session.IsDirty = true;
            RebuildAndRefresh(false);
            string hlKey = fieldKey == "BottomDoubleLock" ? "FootW" : fieldKey;
            _session.HighlightParamsTemporarily(new string[] { hlKey }, 2200);
        }

        private void WireHighlightTrigger(FrameworkElement el, string paramKey)
        {
            if (el == null || string.IsNullOrWhiteSpace(paramKey))
                return;

            el.MouseEnter += delegate
            {
                _session.ActiveHighlightParamKey = paramKey;
            };
            el.MouseLeave += delegate
            {
                if (!el.IsKeyboardFocusWithin && string.Equals(_session.ActiveHighlightParamKey, paramKey, StringComparison.OrdinalIgnoreCase))
                    _session.ActiveHighlightParamKey = "";
            };
            el.GotKeyboardFocus += delegate
            {
                _session.ActiveHighlightParamKey = paramKey;
            };
            el.LostKeyboardFocus += delegate
            {
                if (!el.IsMouseOver && string.Equals(_session.ActiveHighlightParamKey, paramKey, StringComparison.OrdinalIgnoreCase))
                    _session.ActiveHighlightParamKey = "";
            };
        }

        // ==================== Dynamic Parameter Fields ====================

        private void RebuildDynamicFieldsForDesign(DielineDesign design, DielineSpec spec)
        {
            _dynamicFields.Clear();
            if (_sizeFieldsGrid != null) _sizeFieldsGrid.Children.Clear();
            if (_commonDetailsGrid != null) _commonDetailsGrid.Children.Clear();
            if (_advancedDetailsGrid != null) _advancedDetailsGrid.Children.Clear();
            if (_windowFieldsGrid != null) _windowFieldsGrid.Children.Clear();

            DielineFieldSpec[] visible = design.GetVisibleFields();
            int sizeCount = 0;
            int commonCount = 0;
            int advancedCount = 0;

            for (int i = 0; i < visible.Length; i++)
            {
                DielineFieldSpec f = visible[i];
                if (string.Equals(f.Key, "Board", StringComparison.OrdinalIgnoreCase))
                    continue; // Board has dedicated Stock + BoardBox row

                if (string.Equals(f.Section, "Size", StringComparison.OrdinalIgnoreCase))
                {
                    AddNumericField(_sizeFieldsGrid, f, spec);
                    sizeCount++;
                }
                else if (string.Equals(f.Section, "Windows", StringComparison.OrdinalIgnoreCase))
                {
                    AddNumericField(_windowFieldsGrid, f, spec);
                }
                else
                {
                    if (f.IsAdvanced)
                    {
                        AddNumericField(_advancedDetailsGrid, f, spec);
                        advancedCount++;
                    }
                    else
                    {
                        AddNumericField(_commonDetailsGrid, f, spec);
                        commonCount++;
                    }
                }
            }

            if (_sizeFieldsGrid != null)
                _sizeFieldsGrid.Columns = Math.Max(2, Math.Min(3, sizeCount));
            if (_commonDetailsSection != null)
                _commonDetailsSection.Visibility = commonCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_advancedDetailsSection != null)
                _advancedDetailsSection.Visibility = advancedCount > 0 ? Visibility.Visible : Visibility.Collapsed;

            SyncAdvancedToggleUi();
        }

        private void AddNumericField(Panel host, DielineFieldSpec field, DielineSpec spec)
        {
            if (host == null || field == null)
                return;

            PropertyInfo prop = typeof(DielineSpec).GetProperty(field.Key);
            double val = 0;
            if (prop != null && spec != null)
                val = Convert.ToDouble(prop.GetValue(spec, null), CultureInfo.InvariantCulture);

            TextBox box = new TextBox
            {
                Text = DielineNet.FormatMm(val),
                Height = 31,
                MaxLength = 10,
                ToolTip = field.Label,
                Tag = field
            };
            box.TextChanged += delegate
            {
                if (_syncingUi) return;
                _session.ActiveHighlightParamKey = field.Key;
                ScheduleRebuild();
            };

            _dynamicFields[field.Key] = box;

            StackPanel slot = new StackPanel { Margin = new Thickness(3, 1, 3, 7) };
            TextBlock lbl = new TextBlock
            {
                Text = field.Label,
                FontSize = 11.5,
                Margin = new Thickness(3, 0, 0, 3)
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            slot.Children.Add(lbl);
            slot.Children.Add(box);
            WireHighlightTrigger(slot, field.Key);
            WireHighlightTrigger(box, field.Key);
            host.Children.Add(slot);
        }

        private void SyncDynamicFieldValues()
        {
            DielineSpec spec = _session.Spec;
            foreach (KeyValuePair<string, TextBox> kv in _dynamicFields)
            {
                PropertyInfo prop = typeof(DielineSpec).GetProperty(kv.Key);
                if (prop == null) continue;
                double val = Convert.ToDouble(prop.GetValue(spec, null), CultureInfo.InvariantCulture);
                string formatted = DielineNet.FormatMm(val);
                if (kv.Value.Text != formatted)
                    kv.Value.Text = formatted;
            }
            if (_boardBox != null)
            {
                string bText = DielineNet.FormatMm(spec.Board);
                if (_boardBox.Text != bText) _boardBox.Text = bText;
            }
        }

        private void SyncAdvancedToggleUi()
        {
            if (_advancedDetailsGrid != null)
                _advancedDetailsGrid.Visibility = _advancedExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (_advancedToggleArrow != null)
                _advancedToggleArrow.Text = _advancedExpanded ? "收起" : "展开";
        }

        private void ScheduleRebuild()
        {
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void OnDebounceTick(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            CommitInputsAndRebuild();
        }

        private void CommitInputsAndRebuild()
        {
            if (_detached || _syncingUi)
                return;

            DielineSpec spec = _session.Spec;
            try
            {
                // Board thickness
                if (_boardBox != null)
                {
                    double boardVal;
                    if (!TryParseNumber(_boardBox.Text, out boardVal))
                        throw new ArgumentException("纸厚请填写数字");
                    spec.Board = boardVal;
                    _syncingUi = true;
                    try
                    {
                        if (_stockCombo != null)
                            _stockCombo.SelectedIndex = Math.Max(0, PaperPreset.FindIndexByThickness(boardVal));
                    }
                    finally { _syncingUi = false; }
                }

                // Dynamic fields
                foreach (KeyValuePair<string, TextBox> kv in _dynamicFields)
                {
                    double v;
                    DielineFieldSpec meta = kv.Value.Tag as DielineFieldSpec;
                    string label = meta != null ? meta.Label : kv.Key;
                    if (!TryParseNumber(kv.Value.Text, out v))
                        throw new ArgumentException(label + " 请填写有效数字");

                    PropertyInfo prop = typeof(DielineSpec).GetProperty(kv.Key);
                    if (prop == null) continue;
                    if (prop.PropertyType == typeof(int))
                    {
                        if (Math.Abs(v - Math.Floor(v)) > 1e-6 || v < 1 || v > 20)
                            throw new ArgumentException(label + " 请填写 1 至 20 的整数");
                        prop.SetValue(spec, (int)v, null);
                    }
                    else
                    {
                        prop.SetValue(spec, v, null);
                    }
                }

                if (_customLinesBox != null)
                    spec.Custom = _customLinesBox.Text ?? "";

                if (_reliefGapBox != null)
                {
                    double rg;
                    if (!TryParseNumber(_reliefGapBox.Text, out rg) || rg < 0 || rg > 8.0)
                        throw new ArgumentException("水口宽度请填写 0（自动）或 0.5 至 8 mm 的数字");
                    spec.ReliefGap = rg;
                }
                if (_slotWidthBox != null)
                {
                    double sw;
                    if (!TryParseNumber(_slotWidthBox.Text, out sw) || sw < 0 || sw > 12.0)
                        throw new ArgumentException("实体锁槽宽度请填写 0（自动）或 0.8 至 12 mm 的数字");
                    spec.SlotWidth = sw;
                }

                _session.IsDirty = true;
                RebuildAndRefresh(false);
            }
            catch (Exception ex)
            {
                ShowBuildErrorState(ex.Message);
            }
        }

        private void RebuildAndRefresh(bool forcePartRebuild)
        {
            _session.RebuildGeometry(true);
            RefreshAfterBuild(forcePartRebuild);
        }

        private void RefreshAfterBuild(bool forcePartRebuild)
        {
            bool valid = _session.IsValid;
            DielineNet net = _session.Net;
            DielineCheckReport report = _session.CheckReport;

            if (_exportPrimaryBtn != null) _exportPrimaryBtn.IsEnabled = valid;
            if (_collapsedExportBtn != null) _collapsedExportBtn.IsEnabled = valid;
            if (_saveJsonBtn != null) _saveJsonBtn.IsEnabled = valid;
            if (_saveTemplateBtn != null) _saveTemplateBtn.IsEnabled = valid;
            if (_librarySaveTemplateBtn != null) _librarySaveTemplateBtn.IsEnabled = valid;

            if (!valid)
            {
                SyncOrientationControls(_session.Design, _session.Spec);
                ShowBuildErrorState(_session.LastError);
                return;
            }

            SyncOrientationControls(_session.Design, _session.Spec);
            if (_emptyStateHost != null) _emptyStateHost.Visibility = Visibility.Collapsed;

            // Update banner (show missing-field hint, or flat-lock-bottom orientation fix action, else hide)
            DielineIssue flatOrientIssue = report != null
                ? report.Issues.FirstOrDefault(i => string.Equals(i.Code, "FLAT_LOCK_BOTTOM_ORIENTATION", StringComparison.Ordinal))
                : null;
            string orientKey = _session.Spec != null ? (_session.Spec.Id + ":" + _session.Spec.SizeText) : "";

            if (_session.MissingFields.Count > 0)
            {
                _banner.Show(
                    "已按标准尺寸预览，请确认或补齐：" + string.Join("、", _session.MissingFields.ToArray()),
                    ToastLevel.Info,
                    "知道了",
                    delegate
                    {
                        _session.MissingFields.Clear();
                        _banner.Hide();
                        if (_bannerHost != null) _bannerHost.Visibility = Visibility.Collapsed;
                    },
                    true);
                if (_bannerHost != null) _bannerHost.Visibility = Visibility.Visible;
            }
            else if (flatOrientIssue != null && _session.Spec != null && !string.Equals(_dismissedOrientationBannerKey, orientKey, StringComparison.Ordinal))
            {
                double recL, recW, recH;
                DielineSpec.ComputeTubularOrientation(_session.Spec.L, _session.Spec.W, _session.Spec.H, 0, out recL, out recW, out recH);
                string btnLabel = "切为小面做底 " + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW) + "·高" + DielineNet.FormatMm(recH);
                _banner.Show(
                    "当前宽 W(" + DielineNet.FormatMm(_session.Spec.W) + ") > 高 H(" + DielineNet.FormatMm(_session.Spec.H) + ")，属于非常规扁底结构，底片比盒身还高且费纸。",
                    ToastLevel.Warning,
                    btnLabel,
                    delegate
                    {
                        _dismissedOrientationBannerKey = orientKey;
                        ApplyTubularOrientationFromUi(0);
                    },
                    true);
                if (_bannerHost != null) _bannerHost.Visibility = Visibility.Visible;
            }
            else
            {
                _banner.Hide();
                if (_bannerHost != null) _bannerHost.Visibility = Visibility.Collapsed;
            }

            // Multi-part selector pills
            if (forcePartRebuild || _lastRenderedPartCount != net.Parts.Count)
            {
                RebuildPartSelectorPills(net);
                _lastRenderedPartCount = net.Parts.Count;
            }

            // Quality check dot & details
            if (_statusDot != null)
            {
                _statusDot.SetResourceReference(
                    Shape.FillProperty,
                    report != null && report.HasWarnings ? "WarningBrush" : "SuccessBrush");
            }

            if (_qualityCheckDetail != null && report != null)
            {
                if (report.Issues.Count == 0)
                {
                    _qualityCheckDetail.Text = "✓ " + report.Summary + "（共 " + net.Parts.Count + " 个部件，刀长 "
                        + DielineNet.FormatMm(Math.Round(net.CutLength, 1)) + " mm，压痕 "
                        + DielineNet.FormatMm(Math.Round(net.FoldLength, 1)) + " mm）";
                }
                else
                {
                    List<string> lines = new List<string>();
                    for (int i = 0; i < report.Issues.Count; i++)
                    {
                        DielineIssue iss = report.Issues[i];
                        string prefix = iss.Severity == DielineIssueSeverity.Error ? "× " : "⚠ ";
                        lines.Add(prefix + iss.Message);
                    }
                    _qualityCheckDetail.Text = string.Join("\n", lines.ToArray());
                }
            }

            if (_craftAutoHint != null && _session.Spec != null)
            {
                DielineSpec sp = _session.Spec;
                _craftAutoHint.Text = "当前生效：水口 "
                    + (sp.EnableRelief ? (DielineNet.FormatMm(sp.EffectiveReliefGap) + " mm" + (sp.ReliefGap <= 0 ? "（自动）" : "")) : "已关闭")
                    + " · 锁槽 " + DielineNet.FormatMm(sp.EffectiveSlotWidth) + " mm" + (sp.SlotWidth <= 0 ? "（自动）" : "");
            }

            UpdateExportSummaryUi();
            RedrawCanvas();
        }

        private void ShowBuildErrorState(string message)
        {
            if (_exportPrimaryBtn != null) _exportPrimaryBtn.IsEnabled = false;
            if (_collapsedExportBtn != null) _collapsedExportBtn.IsEnabled = false;
            if (_saveJsonBtn != null) _saveJsonBtn.IsEnabled = false;
            if (_saveTemplateBtn != null) _saveTemplateBtn.IsEnabled = false;
            if (_librarySaveTemplateBtn != null) _librarySaveTemplateBtn.IsEnabled = false;

            if (_statusDot != null)
                _statusDot.SetResourceReference(Shape.FillProperty, "DangerBrush");
            if (_topStatsText != null)
                _topStatsText.Text = "参数待修正";
            if (_qualityCheckDetail != null)
                _qualityCheckDetail.Text = "× " + (message ?? "请检查右侧结构参数");

            if (_session.Design != null && _session.Design.RequiresLengthGeWidth && _session.Spec != null && _session.Spec.L < _session.Spec.W)
            {
                _banner.Show(
                    message ?? "当前长 L 小于宽 W，插底结构要求长 ≥ 宽",
                    ToastLevel.Warning,
                    "互换长宽",
                    delegate
                    {
                        double tmp = _session.Spec.L;
                        _session.Spec.L = _session.Spec.W;
                        _session.Spec.W = tmp;
                        _syncingUi = true;
                        try { SyncDynamicFieldValues(); }
                        finally { _syncingUi = false; }
                        RebuildAndRefresh(false);
                    },
                    false);
            }
            else
            {
                _banner.Show(message ?? "请检查右侧结构参数", ToastLevel.Warning, "恢复示例", delegate { _session.ResetToSample(); }, false);
            }
            if (_bannerHost != null) _bannerHost.Visibility = Visibility.Visible;

            if (_paperCanvas != null) _paperCanvas.Children.Clear();
            if (_emptyStateHost != null)
            {
                Button resetBtn = new Button
                {
                    Content = "恢复标准示例参数",
                    Padding = new Thickness(16, 0, 16, 0)
                };
                resetBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
                resetBtn.Click += delegate { _session.ResetToSample(); };
                _emptyStateHost.Content = ToolArt.BuildDielineEmptyState(resetBtn);
                _emptyStateHost.Visibility = Visibility.Visible;
            }
        }

        private void RebuildPartSelectorPills(DielineNet net)
        {
            if (_partSelectorHost == null || _partSelectorPanel == null)
                return;

            _partSelectorPanel.Children.Clear();
            if (net == null || net.Parts.Count <= 1)
            {
                _partSelectorHost.Visibility = Visibility.Collapsed;
                return;
            }

            _partSelectorHost.Visibility = Visibility.Visible;
            string group = "DielinePart_" + _session.TaskId;

            RadioButton allBtn = new RadioButton
            {
                Content = "全部 (" + net.Parts.Count + ")",
                GroupName = group,
                IsChecked = _session.ActivePartIndex < 0,
                Padding = new Thickness(10, 2, 10, 2),
                FontSize = 11.5,
                MinHeight = 24
            };
            allBtn.SetResourceReference(FrameworkElement.StyleProperty, "SegmentedItem");
            allBtn.Checked += delegate
            {
                _session.ActivePartIndex = -1;
                FitView();
            };
            _partSelectorPanel.Children.Add(allBtn);

            int maxPills = Math.Min(net.Parts.Count, 6);
            for (int i = 0; i < maxPills; i++)
            {
                int partIdx = i;
                RadioButton partBtn = new RadioButton
                {
                    Content = net.Parts[i].Name,
                    GroupName = group,
                    IsChecked = _session.ActivePartIndex == partIdx,
                    Padding = new Thickness(10, 2, 10, 2),
                    FontSize = 11.5,
                    MinHeight = 24
                };
                partBtn.SetResourceReference(FrameworkElement.StyleProperty, "SegmentedItem");
                partBtn.Checked += delegate
                {
                    _session.ActivePartIndex = partIdx;
                    FitView();
                };
                _partSelectorPanel.Children.Add(partBtn);
            }

            if (net.Parts.Count > maxPills)
            {
                ComboBox moreCombo = new ComboBox
                {
                    Height = 24,
                    MinWidth = 86,
                    FontSize = 11.5,
                    Margin = new Thickness(4, 0, 2, 0),
                    ToolTip = "选择更多分件"
                };
                moreCombo.Items.Add("更多部件…");
                for (int i = maxPills; i < net.Parts.Count; i++)
                    moreCombo.Items.Add(net.Parts[i].Name);
                moreCombo.SelectedIndex = 0;
                moreCombo.SelectionChanged += delegate
                {
                    if (moreCombo.SelectedIndex > 0)
                    {
                        _session.ActivePartIndex = maxPills + moreCombo.SelectedIndex - 1;
                        FitView();
                    }
                };
                _partSelectorPanel.Children.Add(moreCombo);
            }
        }

        private void UpdateBoxMetaUi()
        {
            DielineDesign d = _session.Design;
            if (d == null) return;
            if (_boxCodeBadge != null) _boxCodeBadge.Text = d.Code;
            if (_boxNameBadge != null) _boxNameBadge.Text = d.Name;
            if (_boxCardTitle != null) _boxCardTitle.Text = d.Name;
            if (_boxCardCode != null) _boxCardCode.Text = d.Code;
            if (_boxCardGroup != null) _boxCardGroup.Text = "分类：" + d.Group + (d.IsHalfPiece ? " · 半片双拼结构" : "");
            if (_boxCardHint != null) _boxCardHint.Text = d.HintText;
            if (_paramBoxHint != null) _paramBoxHint.Text = d.HintText;
            UpdateFavoriteButtonIcon();
        }

        private void UpdateFavoriteButtonIcon()
        {
            if (_quickFavoriteBtn == null || _session.Design == null)
                return;
            bool fav = _session.UserLibrary != null && _session.UserLibrary.IsFavorite(_session.Design.Code);
            if (fav)
            {
                _quickFavoriteBtn.Content = UiTheme.BuildSolidIcon("IconGeoStarFilled", 15, "#F59E0B");
                _quickFavoriteBtn.ToolTip = "已收藏（点击取消收藏）";
            }
            else
            {
                _quickFavoriteBtn.Content = UiTheme.BuildStrokeIcon("IconGeoStar", 15, "IconDefaultBrush");
                _quickFavoriteBtn.ToolTip = "收藏当前盒型";
            }
        }

        private void UpdateAiPrefillUi()
        {
            bool hasPrefill = _session.PrefilledFields.Count > 0;
            if (_aiPrefillBadge != null)
                _aiPrefillBadge.Visibility = hasPrefill ? Visibility.Visible : Visibility.Collapsed;
            if (_aiPrefillBadgeText != null && hasPrefill)
                _aiPrefillBadgeText.Text = string.IsNullOrEmpty(_session.PrefillSummary) ? "AI 预填" : _session.PrefillSummary;
        }

        private void UpdateExportSummaryUi()
        {
            DielineDesign d = _session.Design;
            DielineSpec s = _session.Spec;
            DielineNet n = _session.Net;
            if (d == null || s == null)
                return;

            string dim = d.SupportsHeight
                ? (s.SizeText + " mm")
                : (DielineNet.FormatMm(s.L) + " × " + DielineNet.FormatMm(s.W) + " mm");

            List<string> exts = new List<string>();
            if (_session.ExportSvg) exts.Add("SVG");
            if (_session.ExportDxf) exts.Add("DXF");
            if (_session.ExportPdf) exts.Add("PDF");
            if (_session.ExportCheckSvg) exts.Add("核尺寸");
            if (_session.ExportWorkOrder) exts.Add("工单");

            if (_footerSummaryText != null)
            {
                string summary = d.Code + " · " + dim + " · " + string.Join("/", exts.ToArray());
                _footerSummaryText.Text = summary;
                _footerSummaryText.ToolTip = summary;
            }

            if (_exportSpecSummary != null && n != null)
            {
                _exportSpecSummary.Text = "整图展开：" + DielineNet.FormatMm(n.Width) + " × " + DielineNet.FormatMm(n.Height)
                    + " mm  ·  部件 " + n.Parts.Count + " 件  ·  基准：" + DielineSpec.GetBasisDisplayName(s.Basis);
            }
        }

        // ==================== White-Paper Vector Canvas Renderer ====================

        private void RedrawCanvas()
        {
            if (_detached || _paperCanvas == null || _viewport == null)
                return;

            _paperCanvas.Children.Clear();
            if (_legendHost != null) _legendHost.Children.Clear();

            DielineNet net = _session.Net;
            DielineSpec spec = _session.Spec;
            DielineDesign design = _session.Design;
            if (net == null || spec == null || design == null)
                return;

            int partIdx = _session.ActivePartIndex;
            List<DielinePart> parts = (partIdx >= 0 && partIdx < net.Parts.Count)
                ? new List<DielinePart> { net.Parts[partIdx] }
                : net.Parts;
            Rect r = (partIdx >= 0 && partIdx < net.Parts.Count)
                ? parts[0].Bounds
                : new Rect(0, 0, net.Width, net.Height);

            double cutMm = Math.Round(parts.Sum(p => p.CutLengthMm), 1);
            double foldMm = Math.Round(parts.Sum(p => p.FoldLengthMm), 1);

            if (_topStatsText != null)
            {
                _topStatsText.Text = "展开 " + DielineNet.FormatMm(r.Width) + "×" + DielineNet.FormatMm(r.Height)
                    + " mm · 刀长 " + DielineNet.FormatMm(cutMm)
                    + " · 压痕 " + DielineNet.FormatMm(foldMm) + " mm";
            }

            if (_bottomMetaText != null)
            {
                string dimText = design.SupportsHeight
                    ? (spec.SizeText + " mm")
                    : (DielineNet.FormatMm(spec.L) + " × " + DielineNet.FormatMm(spec.W) + " mm");
                _bottomMetaText.Text = dimText + " · " + DielineSpec.GetBasisDisplayName(spec.Basis) + " · 纸厚 " + DielineNet.FormatMm(spec.Board) + " mm";
            }

            // Build layer legend for layers present in active parts (0..4 including ReverseCrease)
            if (_legendHost != null)
            {
                Brush[] brushes = new Brush[] { CutBrush, CreaseBrush, PerfBrush, GlueBrush, ReverseCreaseBrush };
                string[] labels = new string[] { "刀线", "压痕", "易撕", "贴胶", "反压线" };
                int addedLegend = 0;
                for (int i = 0; i < 5; i++)
                {
                    if (!parts.Any(p => p.GetPaths(i).Count > 0))
                        continue;
                    Line ln = new Line
                    {
                        X1 = 0,
                        X2 = 16,
                        Y1 = 1,
                        Y2 = 1,
                        VerticalAlignment = VerticalAlignment.Center,
                        Stroke = brushes[i],
                        StrokeThickness = 2.0,
                        Margin = new Thickness(addedLegend == 0 ? 0 : 10, 0, 4, 0)
                    };
                    if (i > 0) ln.StrokeDashArray = LegendDash;
                    TextBlock tb = new TextBlock
                    {
                        Text = labels[i],
                        FontSize = 11.5,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    _legendHost.Children.Add(ln);
                    _legendHost.Children.Add(tb);
                    addedLegend++;
                }
            }

            double viewW = _viewport.ActualWidth;
            double viewH = _viewport.ActualHeight;
            if (viewW < 60 || viewH < 60 || r.Width <= 0 || r.Height <= 0)
                return;

            bool showDims = _session.ShowDimensions;
            double paperMargin = showDims ? 44.0 : 22.0;
            double outerPad = 24.0;
            double availW = Math.Max(40.0, viewW - 2.0 * (paperMargin + outerPad));
            double availH = Math.Max(40.0, viewH - 2.0 * (paperMargin + outerPad));
            double baseScale = Math.Min(availW / r.Width, availH / r.Height);
            double scale = baseScale * _session.Zoom;

            double drawW = r.Width * scale;
            double drawH = r.Height * scale;
            double x = (viewW - drawW) * 0.5 + _session.Pan.X;
            double y = (viewH - drawH) * 0.5 + _session.Pan.Y;

            if (_zoomLabel != null)
                _zoomLabel.Text = Math.Round(_session.Zoom * 100.0) + "%";

            // Crisp White-Paper Artboard (SHARP 90-degree corners, CornerRadius = 0!)
            Border paperSheet = new Border
            {
                Width = drawW + 2.0 * paperMargin,
                Height = drawH + 2.0 * paperMargin,
                Background = Brushes.White,
                BorderBrush = PaperBorderBrush,
                BorderThickness = new Thickness(UiTheme.IsDark ? 0 : 1),
                CornerRadius = new CornerRadius(0),
                SnapsToDevicePixels = true,
                Effect = new DropShadowEffect
                {
                    Color = UiTheme.ColorOf("ShadowColor"),
                    BlurRadius = 22,
                    ShadowDepth = 6,
                    Direction = 270,
                    Opacity = UiTheme.IsDark ? 0.36 : 0.16
                }
            };
            PlaceOnCanvas(paperSheet, x - paperMargin, y - paperMargin);

            // Render vector layers on paper (Glue -> Perf -> ReverseCrease -> Crease -> Cut so cut lines stay crisp on top)
            int[] drawOrder = new int[] { 3, 2, 4, 1, 0 };
            for (int pIdx = 0; pIdx < parts.Count; pIdx++)
            {
                DielinePart part = parts[pIdx];
                for (int k = 0; k < drawOrder.Length; k++)
                {
                    int layerIdx = drawOrder[k];
                    if (!IsLayerVisible(layerIdx))
                        continue;
                    PaintLayer(_paperCanvas, part, layerIdx, scale, x - r.X * scale, y - r.Y * scale, false);
                }
            }

            IList<string> activeHighlights = _session.GetEffectiveHighlightKeys();
            bool hasActiveHighlights = activeHighlights != null && activeHighlights.Count > 0;
            bool showPartLabels = _session.ShowPartLabels;

            if (showDims)
            {
                // Clean outer sheet envelope dimensions (max 2 decimals via DielineNet.FormatMm!)
                DrawDimensionLine(x, y - 22.0, drawW, false, DielineNet.FormatMm(r.Width) + " mm");
                DrawDimensionLine(x - 22.0, y, drawH, true, DielineNet.FormatMm(r.Height) + " mm");

                for (int i = 0; i < parts.Count; i++)
                {
                    DielinePart p = parts[i];
                    if (parts.Count > 1 && p.Bounds.Width * scale > 60.0)
                    {
                        double labelX = x + (p.Bounds.X - r.X + p.Bounds.Width * 0.5) * scale;
                        double labelY = design.Id == 213
                            ? y + (p.Bounds.Y - r.Y + p.Bounds.Height * 0.5) * scale
                            : y + drawH + 19.0;
                        DrawPaperLabel(p.Name, labelX, labelY, false);
                    }
                }
            }

            // Structural Part Callouts (SLQMF-style emerald/teal annotations) + Active Field Highlight Overlay!
            List<Rect> occupiedLabelRects = new List<Rect>();
            if (showPartLabels || hasActiveHighlights)
            {
                List<DielineAnnotation> normalAnns = new List<DielineAnnotation>();
                List<DielineAnnotation> highlightedAnns = new List<DielineAnnotation>();

                for (int i = 0; i < parts.Count; i++)
                {
                    DielinePart p = parts[i];
                    if (p.Annotations == null) continue;
                    for (int ai = 0; ai < p.Annotations.Count; ai++)
                    {
                        DielineAnnotation ann = p.Annotations[ai];
                        if (ann == null) continue;
                        if (MatchesAnyHighlightKey(ann.ParamKey, activeHighlights))
                            highlightedAnns.Add(ann);
                        else if (showPartLabels)
                            normalAnns.Add(ann);
                    }
                }

                // Draw non-highlighted structural part callouts first (priority-sorted with collision avoidance)
                if (showPartLabels && normalAnns.Count > 0)
                {
                    normalAnns.Sort(delegate(DielineAnnotation a, DielineAnnotation b) { return a.Priority.CompareTo(b.Priority); });
                    for (int i = 0; i < normalAnns.Count; i++)
                    {
                        DrawStructuralAnnotation(normalAnns[i], r, scale, x, y, false, occupiedLabelRects, hasActiveHighlights);
                    }
                }

                // Draw active hover/focus/AI-changed highlight ON TOP with high-contrast amber glow + live mm pill!
                for (int i = 0; i < highlightedAnns.Count; i++)
                {
                    DrawStructuralAnnotation(highlightedAnns[i], r, scale, x, y, true, occupiedLabelRects, false);
                }
            }
        }

        private static bool MatchesAnyHighlightKey(string annotationKey, IList<string> activeKeys)
        {
            if (string.IsNullOrWhiteSpace(annotationKey) || activeKeys == null || activeKeys.Count == 0)
                return false;
            string ak = annotationKey.Trim();
            for (int i = 0; i < activeKeys.Count; i++)
            {
                string hk = activeKeys[i];
                if (string.Equals(ak, hk, StringComparison.OrdinalIgnoreCase))
                    return true;
                // Friendly cross-aliases between UI controls and engine annotations
                if ((string.Equals(hk, "Slot", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "Gap", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(hk, "Gap", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "Slot", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(hk, "Lock", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "LockSlit", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(hk, "BottomDoubleLock", StringComparison.OrdinalIgnoreCase) && (string.Equals(ak, "FootW", StringComparison.OrdinalIgnoreCase) || string.Equals(ak, "FootH", StringComparison.OrdinalIgnoreCase)))
                    || (string.Equals(hk, "EnableRelief", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "ReliefGap", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(hk, "OffsetX", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "WinW", StringComparison.OrdinalIgnoreCase))
                    || (string.Equals(hk, "OffsetY", StringComparison.OrdinalIgnoreCase) && string.Equals(ak, "WinH", StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            return false;
        }

        private void DrawStructuralAnnotation(
            DielineAnnotation ann,
            Rect sheetRect,
            double scale,
            double originX,
            double originY,
            bool highlighted,
            List<Rect> occupiedRects,
            bool dimWhenOtherHighlighted)
        {
            double dx = originX - sheetRect.X * scale;
            double dy = originY - sheetRect.Y * scale;

            Point p1 = new Point(ann.P1.X * scale + dx, ann.P1.Y * scale + dy);
            Point p2 = new Point(ann.P2.X * scale + dx, ann.P2.Y * scale + dy);
            Point anchor = new Point(ann.LabelAnchor.X * scale + dx, ann.LabelAnchor.Y * scale + dy);
            double spanPx = (p2 - p1).Length;

            // Skip tiny non-highlighted secondary callouts when zoomed out to prevent clutter
            if (!highlighted && ann.Priority >= 2 && spanPx < 10.0)
                return;

            double opacity = highlighted ? 1.0 : (dimWhenOtherHighlighted ? 0.58 : 0.94);

            if (highlighted)
            {
                // 1. Translucent amber highlight fill over HighlightBounds (offset by -sheetRect.X/Y -> already in dx/dy!)
                // Note: HighlightBounds is a struct so check explicitly for sane dimensions
                if (!ann.HighlightBounds.IsEmpty && ann.HighlightBounds.Width > 0 && ann.HighlightBounds.Height > 0)
                {
                    Rect hb = new Rect(
                        ann.HighlightBounds.X * scale + dx,
                        ann.HighlightBounds.Y * scale + dy,
                        Math.Max(6.0, ann.HighlightBounds.Width * scale),
                        Math.Max(6.0, ann.HighlightBounds.Height * scale));
                    Rectangle glowRect = new Rectangle
                    {
                        Width = hb.Width,
                        Height = hb.Height,
                        Fill = HighlightFillBrush,
                        Stroke = HighlightStrokeBrush,
                        StrokeThickness = 1.6,
                        RadiusX = 2,
                        RadiusY = 2,
                        SnapsToDevicePixels = false
                    };
                    PlaceOnCanvas(glowRect, hb.X, hb.Y);
                }

                // 2. Bold glowing amber vector stroke over exact feature geometry paths
                if (ann.HighlightPaths != null && ann.HighlightPaths.Count > 0)
                {
                    StreamGeometry geo = new StreamGeometry();
                    using (StreamGeometryContext g = geo.Open())
                    {
                        for (int pi = 0; pi < ann.HighlightPaths.Count; pi++)
                        {
                            DielinePath path = ann.HighlightPaths[pi];
                            if (path.Count < 2) continue;
                            g.BeginFigure(new Point(path[0].X * scale + dx, path[0].Y * scale + dy), false, path.Closed);
                            for (int vi = 1; vi < path.Count; vi++)
                                g.LineTo(new Point(path[vi].X * scale + dx, path[vi].Y * scale + dy), true, false);
                        }
                    }
                    geo.Freeze();
                    System.Windows.Shapes.Path glowPath = new System.Windows.Shapes.Path
                    {
                        Data = geo,
                        Stroke = HighlightStrokeBrush,
                        StrokeThickness = 2.6,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round,
                        SnapsToDevicePixels = false
                    };
                    RenderOptions.SetEdgeMode(glowPath, EdgeMode.Unspecified);
                    _paperCanvas.Children.Add(glowPath);
                }
            }

            // 3. Draw measurement span line P1 -> P2 with crisp end ticks
            if (spanPx >= 4.0)
            {
                Brush lineBrush = highlighted ? HighlightStrokeBrush : PartCalloutLineBrush;
                double thickness = highlighted ? 2.0 : 1.0;

                Line spanLine = new Line
                {
                    X1 = p1.X,
                    Y1 = p1.Y,
                    X2 = p2.X,
                    Y2 = p2.Y,
                    Stroke = lineBrush,
                    StrokeThickness = thickness,
                    Opacity = opacity,
                    SnapsToDevicePixels = false
                };
                _paperCanvas.Children.Add(spanLine);

                // Small perpendicular ticks at endpoints
                Vector dir = p2 - p1;
                dir.Normalize();
                Vector perp = new Vector(-dir.Y, dir.X) * (highlighted ? 4.5 : 3.0);
                Line t1 = new Line
                {
                    X1 = p1.X - perp.X, Y1 = p1.Y - perp.Y,
                    X2 = p1.X + perp.X, Y2 = p1.Y + perp.Y,
                    Stroke = lineBrush, StrokeThickness = thickness, Opacity = opacity
                };
                Line t2 = new Line
                {
                    X1 = p2.X - perp.X, Y1 = p2.Y - perp.Y,
                    X2 = p2.X + perp.X, Y2 = p2.Y + perp.Y,
                    Stroke = lineBrush, StrokeThickness = thickness, Opacity = opacity
                };
                _paperCanvas.Children.Add(t1);
                _paperCanvas.Children.Add(t2);
            }

            // 4. Build callout pill (highlighted shows amber pill with white "部位 + 数值 mm"; normal shows compact emerald/teal label)
            string caption;
            if (highlighted)
            {
                caption = ann.ValueMm > 0
                    ? (ann.Label + " " + DielineNet.FormatMm(ann.ValueMm) + " mm")
                    : ann.Label;
            }
            else
            {
                caption = (ann.Priority == 0 && ann.ValueMm > 0)
                    ? (ann.Label + " " + DielineNet.FormatMm(ann.ValueMm))
                    : ann.Label;
            }

            TextBlock lbl = new TextBlock
            {
                Text = caption,
                FontFamily = UiTheme.ResolveUiFontFamily(),
                FontSize = highlighted ? 11.5 : 10.5,
                FontWeight = highlighted ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = highlighted ? Brushes.White : PartCalloutTextBrush
            };
            UiTheme.ApplyTypographyToElement(lbl);

            Border pill = new Border
            {
                Child = lbl,
                Background = highlighted ? HighlightPillBg : PartCalloutPillBg,
                BorderBrush = highlighted ? HighlightStrokeBrush : PartCalloutPillBorder,
                BorderThickness = new Thickness(highlighted ? 1.0 : 0.8),
                CornerRadius = new CornerRadius(highlighted ? 9 : 6),
                Padding = highlighted ? new Thickness(7, 2, 7, 2) : new Thickness(4, 1, 4, 1),
                Opacity = opacity,
                SnapsToDevicePixels = true
            };
            pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size sz = pill.DesiredSize;

            // Smart collision avoidance for ALL labels (highlighted too when multiple AI edits pulse!)
            double lx = anchor.X - sz.Width * 0.5;
            double ly = anchor.Y - sz.Height * 0.5;
            Rect candidate = new Rect(lx, ly, sz.Width, sz.Height);

            double[,] offsets = new double[,]
            {
                { 0, 0 },
                { 0, -(sz.Height + 4) },
                { 0, sz.Height + 4 },
                { sz.Width * 0.72 + 6, 0 },
                { -(sz.Width * 0.72 + 6), 0 },
                { 0, -(sz.Height * 2 + 8) },
                { 0, sz.Height * 2 + 8 },
                { sz.Width * 0.72 + 6, -(sz.Height + 4) },
                { -(sz.Width * 0.72 + 6), sz.Height + 4 }
            };
            bool placed = false;
            for (int oi = 0; oi < offsets.GetLength(0); oi++)
            {
                Rect test = new Rect(lx + offsets[oi, 0], ly + offsets[oi, 1], sz.Width, sz.Height);
                if (!IntersectsAny(test, occupiedRects))
                {
                    candidate = test;
                    placed = true;
                    break;
                }
            }
            if (!placed && !highlighted && ann.Priority >= 1)
                return; // Gracefully drop overcrowded secondary label instead of piling up

            // Draw subtle leader line if label sits away from span midpoint
            Point mid = spanPx >= 4.0 ? new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5) : anchor;
            Point labelCenter = new Point(candidate.X + candidate.Width * 0.5, candidate.Y + candidate.Height * 0.5);
            if ((labelCenter - mid).Length > Math.Max(sz.Width, sz.Height) * 0.65)
            {
                Line leader = new Line
                {
                    X1 = mid.X,
                    Y1 = mid.Y,
                    X2 = labelCenter.X,
                    Y2 = labelCenter.Y,
                    Stroke = highlighted ? HighlightStrokeBrush : PartCalloutLineBrush,
                    StrokeThickness = highlighted ? 1.4 : 0.8,
                    StrokeDashArray = highlighted ? null : LegendDash,
                    Opacity = opacity * 0.85
                };
                _paperCanvas.Children.Add(leader);
            }

            occupiedRects.Add(new Rect(candidate.X - 2, candidate.Y - 2, candidate.Width + 4, candidate.Height + 4));
            PlaceOnCanvas(pill, candidate.X, candidate.Y);
        }

        private static bool IntersectsAny(Rect rect, List<Rect> existing)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                if (rect.IntersectsWith(existing[i]))
                    return true;
            }
            return false;
        }

        private bool IsLayerVisible(int layerIdx)
        {
            if (layerIdx == 0) return _session.ShowCutLayer;
            if (layerIdx == 1) return _session.ShowCreaseLayer;
            if (layerIdx == 2) return _session.ShowPerfLayer;
            if (layerIdx == 3) return _session.ShowGlueLayer;
            if (layerIdx == 4) return _session.ShowReverseCreaseLayer;
            return true;
        }

        private static void PaintLayer(Canvas target, DielinePart part, int layerIdx, double scale, double dx, double dy, bool small)
        {
            List<DielinePath> paths = part.GetPaths(layerIdx);
            if (paths == null || paths.Count == 0)
                return;

            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                for (int pi = 0; pi < paths.Count; pi++)
                {
                    DielinePath path = paths[pi];
                    if (path.Count < 2) continue;
                    bool isFilled = layerIdx == 3 && path.Closed && !small;
                    g.BeginFigure(new Point(path[0].X * scale + dx, path[0].Y * scale + dy), isFilled, path.Closed);
                    for (int vi = 1; vi < path.Count; vi++)
                    {
                        g.LineTo(new Point(path[vi].X * scale + dx, path[vi].Y * scale + dy), true, false);
                    }
                }
            }
            geo.Freeze();

            System.Windows.Shapes.Path shape = new System.Windows.Shapes.Path
            {
                Data = geo,
                StrokeThickness = small ? 1.0 : (layerIdx == 0 ? 1.45 : 1.25),
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                SnapsToDevicePixels = false
            };
            RenderOptions.SetEdgeMode(shape, EdgeMode.Unspecified);

            if (layerIdx == 0)
            {
                shape.Stroke = CutBrush;
            }
            else if (layerIdx == 1)
            {
                shape.Stroke = CreaseBrush;
                if (!small) shape.StrokeDashArray = CreaseDash;
            }
            else if (layerIdx == 2)
            {
                shape.Stroke = PerfBrush;
                if (!small) shape.StrokeDashArray = PerfDash;
            }
            else if (layerIdx == 4)
            {
                shape.Stroke = ReverseCreaseBrush;
                if (!small) shape.StrokeDashArray = ReverseCreaseDash;
            }
            else
            {
                shape.Stroke = GlueBrush;
                shape.Fill = GlueFillBrush;
                if (!small) shape.StrokeDashArray = GlueDash;
            }

            target.Children.Add(shape);
        }

        private void PlaceOnCanvas(FrameworkElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            _paperCanvas.Children.Add(element);
        }

        private void DrawPaperLabel(string text, double cx, double cy, bool vertical)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontFamily = UiTheme.ResolveUiFontFamily(),
                FontSize = 11.5,
                Background = Brushes.White,
                Foreground = DimTextBrush,
                Padding = new Thickness(4, 0, 4, 0)
            };
            UiTheme.ApplyTypographyToElement(tb);
            if (vertical)
                tb.LayoutTransform = new RotateTransform(-90.0);
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            PlaceOnCanvas(tb, cx - tb.DesiredSize.Width * 0.5, cy - tb.DesiredSize.Height * 0.5);
        }

        private void DrawDimensionLine(double x, double y, double length, bool vertical, string text)
        {
            Polyline pl = new Polyline
            {
                Stroke = DimLineBrush,
                StrokeThickness = 0.85,
                SnapsToDevicePixels = false
            };
            Point[] pts = new Point[]
            {
                new Point(0, -4),
                new Point(0, 4),
                new Point(0, 0),
                new Point(length, 0),
                new Point(length, -4),
                new Point(length, 4)
            };
            for (int i = 0; i < pts.Length; i++)
                pl.Points.Add(vertical ? new Point(pts[i].Y, pts[i].X) : pts[i]);

            PlaceOnCanvas(pl, x, y);
            DrawPaperLabel(text, x + (vertical ? 0 : length * 0.5), y + (vertical ? length * 0.5 : 0), vertical);
        }

        private void ApplyZoom(double factor, Vector focus)
        {
            double oldZoom = _session.Zoom;
            double nextZoom = Math.Max(0.25, Math.Min(24.0, oldZoom * factor));
            _session.Pan = focus + (_session.Pan - focus) * (nextZoom / oldZoom);
            _session.Zoom = nextZoom;
            RedrawCanvas();
        }

        private void FitView()
        {
            _session.Zoom = 1.0;
            _session.Pan = new Vector(0, 0);
            RedrawCanvas();
        }

        // ==================== Box Library (140 Boxes + Favorites + Recent + Templates) ====================

        private void UpdateLibrarySearchChrome()
        {
            string txt = _librarySearchBox != null ? (_librarySearchBox.Text ?? "") : "";
            if (_librarySearchPlaceholder != null)
                _librarySearchPlaceholder.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Visible : Visibility.Collapsed;
            if (_libraryClearSearchBtn != null)
                _libraryClearSearchBtn.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateLibraryFilterHighlight()
        {
            string scope = _session.LibraryScope;
            string cat = _session.LibraryCategory;

            foreach (KeyValuePair<string, Button> kv in _libraryScopeBtns)
            {
                bool active = string.Equals(kv.Key, scope, StringComparison.Ordinal) && (kv.Key != "all" || string.IsNullOrEmpty(cat));
                kv.Value.Tag = active ? "Active" : null;
                kv.Value.SetResourceReference(FrameworkElement.StyleProperty, active ? "SecondaryButtonCompact" : "GhostButtonCompact");
            }
            foreach (KeyValuePair<string, Button> kv in _libraryCategoryBtns)
            {
                bool active = string.Equals(scope, "all", StringComparison.Ordinal) && string.Equals(kv.Key, cat, StringComparison.Ordinal);
                kv.Value.Tag = active ? "Active" : null;
                kv.Value.SetResourceReference(FrameworkElement.StyleProperty, active ? "SecondaryButtonCompact" : "GhostButtonCompact");
            }
        }

        private void OnLibrarySearchTick(object sender, EventArgs e)
        {
            _librarySearchTimer.Stop();
            RefreshLibraryCards();
        }

        private void RefreshLibraryCards()
        {
            if (_detached || _libraryCardsPanel == null)
                return;

            _libraryCardsPanel.Children.Clear();
            ComputeLibraryCardWidth();

            string scope = _session.LibraryScope;
            string term = (_session.LibrarySearchQuery ?? "").Trim();
            string cat = _session.LibraryCategory;

            if (string.Equals(scope, "templates", StringComparison.Ordinal))
            {
                RenderCustomTemplateCards(term);
                return;
            }

            List<DielineDesign> items;
            if (string.Equals(scope, "favorites", StringComparison.Ordinal))
            {
                IList<string> favs = _session.UserLibrary != null ? _session.UserLibrary.GetFavorites() : new List<string>();
                items = new List<DielineDesign>();
                for (int i = 0; i < favs.Count; i++)
                {
                    DielineDesign d = DielineCatalog.TryGetByCode(favs[i]);
                    if (d != null && MatchesQuickTerm(d, term))
                        items.Add(d);
                }
            }
            else if (string.Equals(scope, "recent", StringComparison.Ordinal))
            {
                IList<string> recents = _session.UserLibrary != null ? _session.UserLibrary.GetRecentBoxes() : new List<string>();
                items = new List<DielineDesign>();
                for (int i = 0; i < recents.Count; i++)
                {
                    DielineDesign d = DielineCatalog.TryGetByCode(recents[i]);
                    if (d != null && MatchesQuickTerm(d, term))
                        items.Add(d);
                }
            }
            else
            {
                items = DielineCatalog.Search(term, string.IsNullOrEmpty(cat) ? null : cat);
            }

            for (int i = 0; i < items.Count; i++)
            {
                _libraryCardsPanel.Children.Add(BuildBoxCard(items[i]));
            }

            if (_libraryCountText != null)
                _libraryCountText.Text = items.Count + " 款";
            if (_libraryEmptyPanel != null)
            {
                _libraryEmptyPanel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (items.Count == 0)
                {
                    if (_libraryEmptyTitle != null)
                    {
                        _libraryEmptyTitle.Text = scope == "favorites"
                            ? "暂无收藏盒型"
                            : (scope == "recent" ? "暂无最近使用记录" : "未找到匹配的盒型");
                    }
                    if (_libraryEmptyHint != null)
                    {
                        _libraryEmptyHint.Text = scope == "favorites"
                            ? "点击任意盒型卡片右上角的星标即可收藏常用盒型"
                            : "可尝试搜索 飞机盒、双插盒、天地盒、HX24 或清空筛选条件";
                    }
                }
            }

            if (_libraryScroll != null)
                _libraryScroll.ScrollToTop();
        }

        private void RenderCustomTemplateCards(string term)
        {
            IList<DielineTemplate> all = _session.UserLibrary != null ? _session.UserLibrary.GetTemplates() : new List<DielineTemplate>();
            List<DielineTemplate> list = new List<DielineTemplate>();
            string q = (term ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < all.Count; i++)
            {
                DielineTemplate t = all[i];
                if (string.IsNullOrEmpty(q)
                    || (t.Name ?? "").ToLowerInvariant().Contains(q)
                    || (t.BoxCode ?? "").ToLowerInvariant().Contains(q)
                    || (t.BoxName ?? "").ToLowerInvariant().Contains(q))
                {
                    list.Add(t);
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                _libraryCardsPanel.Children.Add(BuildTemplateCard(list[i]));
            }

            if (_libraryCountText != null)
                _libraryCountText.Text = list.Count + " 个模板";
            if (_libraryEmptyPanel != null)
            {
                _libraryEmptyPanel.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (list.Count == 0)
                {
                    if (_libraryEmptyTitle != null) _libraryEmptyTitle.Text = "暂无自定义模板";
                    if (_libraryEmptyHint != null) _libraryEmptyHint.Text = "调好常用盒型尺寸后，点击右上角「保存当前为模板」即可复用";
                }
            }
            if (_libraryScroll != null)
                _libraryScroll.ScrollToTop();
        }

        private FrameworkElement BuildBoxCard(DielineDesign design)
        {
            bool isSelected = _session.Design != null && _session.Design.Id == design.Id;
            bool isFav = _session.UserLibrary != null && _session.UserLibrary.IsFavorite(design.Code);

            Border card = new Border
            {
                Width = _lastLibraryCardWidth,
                Height = 148,
                Margin = new Thickness(0, 0, 10, 10),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(isSelected ? 1.5 : 1.0),
                Padding = new Thickness(10, 8, 10, 8),
                Cursor = Cursors.Hand,
                SnapsToDevicePixels = true,
                Tag = "LibraryCard"
            };
            card.SetResourceReference(Border.BackgroundProperty, isSelected ? "SelectedBg" : "SurfaceBg");
            card.SetResourceReference(Border.BorderBrushProperty, isSelected ? "FocusRingBrush" : "PanelBorderBrush");

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(82) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Cached vector thumbnail preview
            Image thumbImg = new Image
            {
                Source = GetOrBuildThumbnail(design, UiTheme.IsDark),
                Stretch = Stretch.Uniform,
                Margin = new Thickness(4, 2, 4, 4),
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
            Grid.SetRow(thumbImg, 0);
            grid.Children.Add(thumbImg);

            // Top-right favorite star toggle
            Button starBtn = new Button
            {
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -2, -2, 0),
                ToolTip = isFav ? "取消收藏" : "收藏此盒型",
                Content = isFav
                    ? UiTheme.BuildSolidIcon("IconGeoStarFilled", 13, "#F59E0B")
                    : UiTheme.BuildStrokeIcon("IconGeoStar", 13, "IconMutedBrush")
            };
            starBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButtonCompact");
            starBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (_session.UserLibrary != null)
                {
                    bool nowFav = _session.UserLibrary.ToggleFavorite(design.Code);
                    starBtn.Content = nowFav
                        ? UiTheme.BuildSolidIcon("IconGeoStarFilled", 13, "#F59E0B")
                        : UiTheme.BuildStrokeIcon("IconGeoStar", 13, "IconMutedBrush");
                    starBtn.ToolTip = nowFav ? "取消收藏" : "收藏此盒型";
                    UpdateFavoriteButtonIcon();
                    if (string.Equals(_session.LibraryScope, "favorites", StringComparison.Ordinal))
                        RefreshLibraryCards();
                }
            };
            Grid.SetRow(starBtn, 0);
            grid.Children.Add(starBtn);

            TextBlock nameText = new TextBlock
            {
                Text = design.Name,
                FontSize = 12.5,
                FontWeight = isSelected ? FontWeights.Medium : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                IsHitTestVisible = false
            };
            nameText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetRow(nameText, 1);
            grid.Children.Add(nameText);

            TextBlock codeText = new TextBlock
            {
                Text = design.Code + " · " + design.Group,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
                IsHitTestVisible = false
            };
            codeText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetRow(codeText, 2);
            grid.Children.Add(codeText);

            card.Child = grid;
            card.ToolTip = design.Title + "\n" + design.HintText;

            card.MouseEnter += delegate
            {
                if (!isSelected)
                    card.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            };
            card.MouseLeave += delegate
            {
                if (!isSelected)
                    card.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            };
            card.MouseLeftButtonUp += delegate
            {
                _session.SelectBox(design.Id, _session.KeepDimensionsOnSwitch, true);
                CloseLibrary();
            };

            return card;
        }

        private FrameworkElement BuildTemplateCard(DielineTemplate tpl)
        {
            DielineDesign design = DielineCatalog.TryGet(tpl.BoxId) ?? DielineCatalog.TryGetByCode(tpl.BoxCode) ?? DielineCatalog.Get(1);

            Border card = new Border
            {
                Width = _lastLibraryCardWidth,
                Height = 166,
                Margin = new Thickness(0, 0, 10, 10),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Cursor = Cursors.Hand,
                SnapsToDevicePixels = true,
                Tag = "LibraryCard"
            };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            card.SetResourceReference(Border.BorderBrushProperty, "PanelBorderBrush");

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(74) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Image thumbImg = new Image
            {
                Source = GetOrBuildThumbnail(design, UiTheme.IsDark),
                Stretch = Stretch.Uniform,
                Margin = new Thickness(4, 2, 4, 2),
                IsHitTestVisible = false
            };
            Grid.SetRow(thumbImg, 0);
            grid.Children.Add(thumbImg);

            TextBlock titleText = new TextBlock
            {
                Text = tpl.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                IsHitTestVisible = false
            };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetRow(titleText, 1);
            grid.Children.Add(titleText);

            TextBlock subText = new TextBlock
            {
                Text = tpl.BoxCode + " · " + tpl.SizeSummary + " mm",
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 6),
                IsHitTestVisible = false
            };
            subText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetRow(subText, 2);
            grid.Children.Add(subText);

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Button renameBtn = new Button
            {
                Content = "重命名",
                Height = 22,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11,
                Margin = new Thickness(0, 0, 4, 0)
            };
            renameBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
            renameBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                PromptRenameTemplate(tpl);
            };

            Button delBtn = new Button
            {
                Content = "删除",
                Height = 22,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11
            };
            delBtn.SetResourceReference(FrameworkElement.StyleProperty, "DangerGhostButton");
            delBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                if (_session.UserLibrary != null && _session.UserLibrary.DeleteTemplate(tpl.Id))
                {
                    _session.NotifyToast("已删除模板：" + tpl.Name, ToastLevel.Info);
                    RefreshLibraryCards();
                }
            };
            actions.Children.Add(renameBtn);
            actions.Children.Add(delBtn);
            Grid.SetRow(actions, 3);
            grid.Children.Add(actions);

            card.Child = grid;
            card.MouseEnter += delegate { card.SetResourceReference(Border.BackgroundProperty, "HoverBg"); };
            card.MouseLeave += delegate { card.SetResourceReference(Border.BackgroundProperty, "SurfaceBg"); };
            card.MouseLeftButtonUp += delegate
            {
                try
                {
                    _session.ApplyTemplate(tpl);
                    _session.NotifyToast("已套用模板：" + tpl.Name, ToastLevel.Success);
                }
                catch (Exception ex)
                {
                    _session.NotifyToast("模板加载失败：" + ex.Message, ToastLevel.Error);
                }
            };

            return card;
        }

        private void ComputeLibraryCardWidth()
        {
            double avail = _libraryScroll != null && _libraryScroll.ActualWidth > 120
                ? _libraryScroll.ActualWidth - 10.0
                : Math.Max(360.0, ActualWidth - 52.0);
            int cols = Math.Max(2, (int)Math.Floor((avail + 10.0) / 186.0));
            double cardW = Math.Floor((avail - cols * 10.0) / cols);
            _lastLibraryCardWidth = Math.Max(148.0, Math.Min(232.0, cardW));
        }

        private void UpdateLibraryCardWidths()
        {
            if (_libraryCardsPanel == null)
                return;
            ComputeLibraryCardWidth();
            for (int i = 0; i < _libraryCardsPanel.Children.Count; i++)
            {
                Border b = _libraryCardsPanel.Children[i] as Border;
                if (b != null && Equals(b.Tag, "LibraryCard"))
                    b.Width = _lastLibraryCardWidth;
            }
        }

        private static DrawingImage GetOrBuildThumbnail(DielineDesign design, bool isDark)
        {
            string key = design.Id + (isDark ? "_D" : "_L");
            lock (ThumbCacheSync)
            {
                DrawingImage cached;
                if (SharedThumbCache.TryGetValue(key, out cached))
                    return cached;
            }

            DrawingGroup group = new DrawingGroup();
            const double thumbW = 140.0;
            const double thumbH = 74.0;
            try
            {
                DielineNet net = new DielineNet(design.CreateSample());
                double scale = Math.Min((thumbW - 8.0) / Math.Max(1.0, net.Width), (thumbH - 8.0) / Math.Max(1.0, net.Height));
                double ox = (thumbW - net.Width * scale) * 0.5;
                double oy = (thumbH - net.Height * scale) * 0.5;

                Pen cutPen = new Pen(isDark ? ThumbCutDarkBrush : ThumbCutLightBrush, 1.05);
                cutPen.LineJoin = PenLineJoin.Round;
                cutPen.Freeze();

                Pen creasePen = new Pen(ThumbCreaseBrush, 0.85);
                creasePen.LineJoin = PenLineJoin.Round;
                creasePen.Freeze();

                Pen extraPen = new Pen(PerfBrush, 0.85);
                extraPen.Freeze();

                using (DrawingContext dc = group.Open())
                {
                    dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, thumbW, thumbH));
                    for (int layerIdx = 3; layerIdx >= 0; layerIdx--)
                    {
                        Pen pen = layerIdx == 0 ? cutPen : (layerIdx == 1 ? creasePen : extraPen);
                        StreamGeometry geo = new StreamGeometry();
                        bool any = false;
                        using (StreamGeometryContext g = geo.Open())
                        {
                            for (int pi = 0; pi < net.Parts.Count; pi++)
                            {
                                List<DielinePath> paths = net.Parts[pi].GetPaths(layerIdx);
                                for (int k = 0; k < paths.Count; k++)
                                {
                                    DielinePath path = paths[k];
                                    if (path.Count < 2) continue;
                                    any = true;
                                    g.BeginFigure(new Point(path[0].X * scale + ox, path[0].Y * scale + oy), false, path.Closed);
                                    for (int vi = 1; vi < path.Count; vi++)
                                        g.LineTo(new Point(path[vi].X * scale + ox, path[vi].Y * scale + oy), true, false);
                                }
                            }
                        }
                        if (any)
                        {
                            geo.Freeze();
                            dc.DrawGeometry(null, pen, geo);
                        }
                    }
                }
            }
            catch
            {
            }

            group.Freeze();
            DrawingImage img = new DrawingImage(group);
            img.Freeze();

            lock (ThumbCacheSync)
            {
                SharedThumbCache[key] = img;
            }
            return img;
        }

        private void RebuildQuickBoxShortcuts()
        {
            if (_quickBoxShortcuts == null || _session.UserLibrary == null)
                return;
            _quickBoxShortcuts.Children.Clear();

            List<string> codes = new List<string>();
            IList<string> favs = _session.UserLibrary.GetFavorites();
            for (int i = 0; i < favs.Count && codes.Count < 4; i++)
                codes.Add(favs[i]);
            IList<string> recents = _session.UserLibrary.GetRecentBoxes();
            for (int i = 0; i < recents.Count && codes.Count < 6; i++)
            {
                if (!codes.Contains(recents[i]))
                    codes.Add(recents[i]);
            }

            if (codes.Count == 0)
            {
                // Default popular quick picks (including factory-standard N15!)
                codes.Add("N15");
                codes.Add("HX24");
                codes.Add("HX1");
                codes.Add("HX39");
            }

            for (int i = 0; i < codes.Count; i++)
            {
                DielineDesign d = DielineCatalog.TryGetByCode(codes[i]);
                if (d == null) continue;
                bool isFav = _session.UserLibrary.IsFavorite(d.Code);
                Button rowBtn = new Button
                {
                    Height = 30,
                    Margin = new Thickness(0, 0, 0, 2),
                    Padding = new Thickness(8, 0, 8, 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                rowBtn.SetResourceReference(FrameworkElement.StyleProperty, "CompactLinkRowButton");

                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement starIcon = isFav
                    ? UiTheme.BuildSolidIcon("IconGeoStarFilled", 11, "#F59E0B")
                    : UiTheme.BuildStrokeIcon("IconGeoDieline", 12, "IconMutedBrush");
                starIcon.Margin = new Thickness(0, 0, 7, 0);
                Grid.SetColumn(starIcon, 0);
                rowGrid.Children.Add(starIcon);

                TextBlock nameTb = new TextBlock
                {
                    Text = d.Name,
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                Grid.SetColumn(nameTb, 1);
                rowGrid.Children.Add(nameTb);

                TextBlock codeTb = new TextBlock
                {
                    Text = d.Code,
                    FontSize = 11,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                codeTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                Grid.SetColumn(codeTb, 2);
                rowGrid.Children.Add(codeTb);

                rowBtn.Content = rowGrid;
                rowBtn.Click += delegate { _session.SelectBox(d.Id, _session.KeepDimensionsOnSwitch, true); };
                _quickBoxShortcuts.Children.Add(rowBtn);
            }
        }

        // ==================== User Actions & Dialogs ====================

        private void SwitchSegment(string seg)
        {
            _session.ActiveSegment = seg;
            SyncActiveSegmentUi();
        }

        private void SyncActiveSegmentUi()
        {
            string seg = _session.ActiveSegment;
            if (_panelBox != null) _panelBox.Visibility = seg == "box" ? Visibility.Visible : Visibility.Collapsed;
            if (_panelParams != null) _panelParams.Visibility = seg == "params" ? Visibility.Visible : Visibility.Collapsed;
            if (_panelCraft != null) _panelCraft.Visibility = seg == "craft" ? Visibility.Visible : Visibility.Collapsed;
            if (_panelExport != null) _panelExport.Visibility = seg == "export" ? Visibility.Visible : Visibility.Collapsed;

            _syncingUi = true;
            try
            {
                if (_tabBox != null) _tabBox.IsChecked = seg == "box";
                if (_tabParams != null) _tabParams.IsChecked = seg == "params";
                if (_tabCraft != null) _tabCraft.IsChecked = seg == "craft";
                if (_tabExport != null) _tabExport.IsChecked = seg == "export";
            }
            finally { _syncingUi = false; }

            if (_paramsScroll != null) _paramsScroll.ScrollToTop();
        }

        private void OnToggleFavoriteClick(object sender, RoutedEventArgs e)
        {
            if (_session.Design == null || _session.UserLibrary == null)
                return;
            bool nowFav = _session.UserLibrary.ToggleFavorite(_session.Design.Code);
            UpdateFavoriteButtonIcon();
            RebuildQuickBoxShortcuts();
            _session.NotifyToast(nowFav ? ("已收藏 " + _session.Design.Name) : ("已取消收藏 " + _session.Design.Name), ToastLevel.Info);
        }

        private void OnStatusPillClick(object sender, RoutedEventArgs e)
        {
            SwitchSegment("craft");
            if (_session.CheckReport != null && _session.CheckReport.HasWarnings)
            {
                DielineIssue warn = _session.CheckReport.Issues.FirstOrDefault(i => i.Severity == DielineIssueSeverity.Warning);
                if (warn != null)
                    _session.NotifyToast("工艺提醒：" + warn.Message, ToastLevel.Warning);
            }
            else if (!_session.IsValid)
            {
                _session.NotifyToast(_session.LastError, ToastLevel.Error);
            }
            else
            {
                _session.NotifyToast("几何与参数检查通过 · " + DielineCatalog.SamplingDisclaimer, ToastLevel.Success);
            }
        }

        private void OnInsertCustomExampleClick(object sender, RoutedEventArgs e)
        {
            if (_customLinesBox == null || _session.Design == null)
                return;
            if (_session.Design.IsOpenCanvas)
            {
                _customLinesBox.Text = "外 0,0 90%,0 100%,15% 100%,100% 0,100%\n折 10%,0 10%,100%\n刀 25%,30% 45%,30% 45%,60% 25%,60% 25%,30%";
            }
            else
            {
                string existing = (_customLinesBox.Text ?? "").Trim();
                string sample = "折 15,0 15,20";
                _customLinesBox.Text = string.IsNullOrEmpty(existing) ? sample : (existing + "\r\n" + sample);
            }
        }

        private void RunExportFromUi()
        {
            try
            {
                DielineExportResult res = _session.ExportNow(null, null);
                SyncOutputDirUi();
                UpdateExportSummaryUi();

                Window owner = _session.Host != null ? _session.Host.OwnerWindow : Window.GetWindow(this);
                UiFeedback.ShowToast(
                    "已导出 " + res.WrittenFiles.Count + " 个刀线文件",
                    ToastLevel.Success,
                    0,
                    "打开目录",
                    delegate { OpenOutputFolder(res.OutputDirectory); },
                    owner);
            }
            catch (Exception ex)
            {
                _session.NotifyToast("导出失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void PromptChooseOutputFolder()
        {
            string startDir = _session.OutputRoot;
            if (string.IsNullOrWhiteSpace(startDir) || !Directory.Exists(startDir))
                startDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog
            {
                Description = "选择刀线输出根目录",
                SelectedPath = startDir,
                ShowNewFolderButton = true
            })
            {
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _session.SetOutputRoot(dlg.SelectedPath);
                    SyncOutputDirUi();
                    _session.NotifyToast("已更改输出目录：" + dlg.SelectedPath, ToastLevel.Info);
                }
            }
        }

        private void OpenOutputFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                if (_session.Host != null)
                {
                    _session.Host.OpenPath(path);
                }
                else
                {
                    Directory.CreateDirectory(path);
                    Process.Start("explorer.exe", "\"" + path + "\"");
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("无法打开目录：" + ex.Message, ToastLevel.Error);
            }
        }

        private void PromptImportJson()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "打开包装刀线参数文件",
                Filter = "刀线参数 (*.json)|*.json|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _session.LoadSpecFromJsonFile(dlg.FileName);
                    _session.NotifyToast("已载入参数：" + System.IO.Path.GetFileName(dlg.FileName), ToastLevel.Success);
                }
                catch (Exception ex)
                {
                    _session.NotifyToast("参数载入失败：" + ex.Message, ToastLevel.Error);
                }
            }
        }

        private void PromptSaveJson()
        {
            if (!_session.IsValid)
            {
                _session.NotifyToast("当前参数未通过校验，无法保存。", ToastLevel.Warning);
                return;
            }
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "保存包装刀线参数",
                Filter = "刀线参数 (*.json)|*.json",
                FileName = _session.Design.Code + "_" + _session.Design.Name + ".json"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _session.SaveSpecToJsonFile(dlg.FileName);
                    _session.NotifyToast("参数已保存", ToastLevel.Success);
                }
                catch (Exception ex)
                {
                    _session.NotifyToast("保存失败：" + ex.Message, ToastLevel.Error);
                }
            }
        }

        private void PromptSaveCustomTemplate()
        {
            if (!_session.IsValid)
            {
                _session.NotifyToast("请先修正结构参数后再保存模板。", ToastLevel.Warning);
                return;
            }

            string defaultName = _session.Design.Name + " " + _session.Spec.SizeText.Replace(" × ", "x");
            string name = ShowInlineInputDialog("保存为自定义模板", "输入便于检索的模板名称：", defaultName);
            if (string.IsNullOrWhiteSpace(name))
                return;

            try
            {
                _session.SaveCurrentAsTemplate(name.Trim());
                _session.NotifyToast("已保存模板：" + name.Trim(), ToastLevel.Success);
                if (_session.IsLibraryOpen && string.Equals(_session.LibraryScope, "templates", StringComparison.Ordinal))
                    RefreshLibraryCards();
            }
            catch (Exception ex)
            {
                _session.NotifyToast("保存模板失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void PromptRenameTemplate(DielineTemplate tpl)
        {
            if (tpl == null || _session.UserLibrary == null)
                return;
            string nextName = ShowInlineInputDialog("重命名模板", "请输入新的模板名称：", tpl.Name);
            if (string.IsNullOrWhiteSpace(nextName))
                return;

            try
            {
                if (_session.UserLibrary.RenameTemplate(tpl.Id, nextName.Trim()))
                {
                    _session.NotifyToast("已重命名为：" + nextName.Trim(), ToastLevel.Success);
                    RefreshLibraryCards();
                }
            }
            catch (Exception ex)
            {
                _session.NotifyToast("重命名失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private string ShowInlineInputDialog(string title, string message, string initialValue)
        {
            TextBox inputBox = new TextBox
            {
                Text = initialValue ?? "",
                Height = 32,
                MaxLength = 60,
                Margin = new Thickness(0, 8, 0, 0)
            };
            inputBox.Loaded += delegate
            {
                inputBox.Focus();
                inputBox.SelectAll();
            };

            DialogOptions opt = new DialogOptions
            {
                Title = title,
                Message = message,
                ConfirmText = "确定",
                CancelText = "取消",
                CustomContent = inputBox,
                ShowCancel = true
            };
            Window owner = _session.Host != null ? _session.Host.OwnerWindow : Window.GetWindow(this);
            DialogActionResult res = UiFeedback.ShowDialog(owner, opt);
            if (res == DialogActionResult.Confirm)
                return (inputBox.Text ?? "").Trim();
            return null;
        }

        // ==================== Responsive Layout & Input Handlers ====================

        private void UpdateResponsiveLayout()
        {
            if (_rightPanel == null || _rightPanelCol == null)
                return;

            double w = ActualWidth;
            bool narrow = w > 10 && w < NarrowBreakpoint;
            _narrowMode = narrow;

            if (narrow)
            {
                _rightPanelCol.Width = new GridLength(0);
                Grid.SetColumn(_rightPanel, 0);
                Grid.SetColumnSpan(_rightPanel, 2);
                _rightPanel.HorizontalAlignment = HorizontalAlignment.Right;
                _rightPanel.Width = Math.Min(324.0, Math.Max(268.0, w - 36.0));
                bool open = _session.IsParamsPanelOpen;
                _rightPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (_drawerBackdrop != null)
                    _drawerBackdrop.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (_closeDrawerBtn != null)
                    _closeDrawerBtn.Visibility = Visibility.Visible;
                if (_collapsedExportBtn != null)
                    _collapsedExportBtn.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                Grid.SetColumn(_rightPanel, 1);
                Grid.SetColumnSpan(_rightPanel, 1);
                _rightPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
                _rightPanel.Width = double.NaN;
                bool open = _session.IsParamsPanelOpen;
                _rightPanelCol.Width = open ? new GridLength(324.0) : new GridLength(0);
                _rightPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (_drawerBackdrop != null)
                    _drawerBackdrop.Visibility = Visibility.Collapsed;
                if (_closeDrawerBtn != null)
                    _closeDrawerBtn.Visibility = Visibility.Collapsed;
                if (_collapsedExportBtn != null)
                    _collapsedExportBtn.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void OnViewportMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_viewport == null) return;
            Point pos = e.GetPosition(_viewport);
            Vector focus = pos - new Point(_viewport.ActualWidth * 0.5, _viewport.ActualHeight * 0.5);
            ApplyZoom(e.Delta > 0 ? 1.18 : (1.0 / 1.18), focus);
            e.Handled = true;
        }

        private void OnViewportMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_viewport == null) return;
            if (e.ClickCount >= 2)
            {
                FitView();
                e.Handled = true;
                return;
            }
            _isDragging = true;
            _dragAnchor = e.GetPosition(_viewport);
            _viewport.CaptureMouse();
        }

        private void OnViewportMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || _viewport == null)
                return;
            Point now = e.GetPosition(_viewport);
            _session.Pan = _session.Pan + (now - _dragAnchor);
            _dragAnchor = now;
            RedrawCanvas();
        }

        private void OnViewportMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_viewport != null && _viewport.IsMouseCaptured)
                _viewport.ReleaseMouseCapture();
            _isDragging = false;
        }

        private void OnViewPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_session.IsLibraryOpen)
                {
                    CloseLibrary();
                    e.Handled = true;
                }
                else if (_narrowMode && _session.IsParamsPanelOpen)
                {
                    _session.IsParamsPanelOpen = false;
                    UpdateResponsiveLayout();
                    e.Handled = true;
                }
            }
        }

        private void OnPreviewDragOver(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (_session.CanAcceptFiles(files))
            {
                e.Effects = DragDropEffects.Copy;
                if (_dropOverlay != null) _dropOverlay.Visibility = Visibility.Visible;
                e.Handled = true;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void OnViewDragLeave(object sender, DragEventArgs e)
        {
            if (_dropOverlay != null) _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnViewDrop(object sender, DragEventArgs e)
        {
            if (_dropOverlay != null) _dropOverlay.Visibility = Visibility.Collapsed;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (_session.CanAcceptFiles(files))
            {
                _session.AcceptFiles(files);
                e.Handled = true;
            }
        }

        private void OnThemeChanged(bool isDark)
        {
            if (_detached) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_detached) return;
                RedrawCanvas();
                if (_session.IsLibraryOpen)
                    RefreshLibraryCards();
            }));
        }

        private void OnUserLibraryChanged()
        {
            if (_detached) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_detached) return;
                UpdateFavoriteButtonIcon();
                RebuildQuickBoxShortcuts();
                if (_session.IsLibraryOpen)
                    RefreshLibraryCards();
            }));
        }

        // ==================== Helpers ====================

        private static bool MatchesQuickTerm(DielineDesign d, string term)
        {
            if (string.IsNullOrWhiteSpace(term))
                return true;
            string q = term.Trim().ToLowerInvariant();
            if (d.Code.ToLowerInvariant().Contains(q)) return true;
            if (d.Name.ToLowerInvariant().Contains(q)) return true;
            if (d.Group.ToLowerInvariant().Contains(q)) return true;
            if (d.Aliases != null)
            {
                for (int i = 0; i < d.Aliases.Length; i++)
                {
                    if (d.Aliases[i].ToLowerInvariant().Contains(q))
                        return true;
                }
            }
            return false;
        }

        private static bool TryParseNumber(string raw, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            return double.TryParse(
                raw.Trim(),
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out value)
                && !double.IsInfinity(value)
                && !double.IsNaN(value);
        }

        private static string ShortenMiddle(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen)
                return text ?? "";
            int head = Math.Max(8, (maxLen - 3) / 2);
            int tail = Math.Max(8, maxLen - 3 - head);
            return text.Substring(0, head) + "…" + text.Substring(text.Length - tail);
        }

        private static Brush FreezeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static DoubleCollection FreezeDash(double a, double b)
        {
            DoubleCollection c = new DoubleCollection { a, b };
            c.Freeze();
            return c;
        }
    }
}
