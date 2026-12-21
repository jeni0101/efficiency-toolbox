using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.Core;
using Box = System.Drawing.RectangleF;
using WinForms = System.Windows.Forms;

namespace Toolbox.Extractor
{
    /// <summary>
    /// Multi-instance WPF workspace view for Extractor (文版提取).
    /// Binds exclusively to its own ExtractorSession — zero shared static UI state.
    /// </summary>
    public sealed class ExtractorView : UserControl
    {
        private const double QueueExpandedWidth = 228.0;
        private const double QueueCompactDockWidth = 192.0;
        private const double ParamsExpandedWidth = 248.0;

        private readonly ExtractorSession _session;
        private readonly InlineBanner _banner;
        private readonly LoadingOverlay _loadingOverlay;

        private bool _syncing;
        private bool _panning;
        private bool _selecting;
        private Point _dragStart;
        private Point _panLast;
        private string _baseStatsText = "";

        private bool _userQueueOpen = true;
        private bool _userParamsOpen = true;
        private bool _queueOverlayOpen;
        private bool _paramsOverlayOpen;
        private bool _advancedExpanded;
        private bool _detached;

        private string _loadedFilePath = "";
        private int _crossfadeSeq;
        private DispatcherTimer _delayedLoadingTimer;
        private readonly Dictionary<string, DrawingImage> _artboardCache = new Dictionary<string, DrawingImage>();
        private readonly Dictionary<string, bool> _toolButtonActiveState = new Dictionary<string, bool>();
        private bool _toolButtonsThemeDirty = true;

        public ExtractorSession Session { get { return _session; } }
        public string TaskId { get { return _session.TaskId; } }
        public bool IsQueuePanelOpen { get { return _session.IsQueuePanelOpen; } }
        public bool IsParamsPanelOpen { get { return _session.IsParamsPanelOpen; } }
        public ExtractorViewMode CurrentViewMode { get { return _session.ViewMode; } }
        public ExtractorTool CurrentTool { get { return _session.ActiveTool; } }

        public ExtractorView()
            : this(new ExtractorSession(null, null, null, null))
        {
        }

        public ExtractorView(ToolTaskContext context)
            : this(new ExtractorSession(context))
        {
        }

        public ExtractorView(ExtractorSession session)
        {
            if (session == null)
                throw new ArgumentNullException("session");
            _session = session;

            UiTheme.EnsureLoaded();
            LoadEmbeddedLayout();

            _banner = UiFeedback.CreateBanner();
            Border bannerHost = Get<Border>("BannerHost");
            if (bannerHost != null)
            {
                bannerHost.Child = _banner;
                bannerHost.Visibility = Visibility.Visible;
            }

            _loadingOverlay = UiFeedback.CreateLoadingOverlay();
            Grid loadingHost = Get<Grid>("LoadingHost");
            if (loadingHost != null)
            {
                loadingHost.Children.Add(_loadingOverlay);
                loadingHost.Visibility = Visibility.Visible;
            }

            // Isolate segmented RadioButton group per tab instance so split-screen panes never conflict!
            string uniqueGroup = "ExtractorMode_" + _session.TaskId;
            SetRadioGroup("Source", uniqueGroup);
            SetRadioGroup("Keys", uniqueGroup);
            SetRadioGroup("Logo", uniqueGroup);

            // Attach 120ms physical sliding pill to the mode segmented control
            Border modeTrack = Get<Border>("ModeTrack");
            StackPanel modePanel = Get<StackPanel>("ModePanel");
            if (modeTrack != null && modePanel != null)
            {
                UiMotion.AttachSegmentedSlider(modeTrack, modePanel);
            }

            PopulateIcons();
            UpdateCanvasPatternBrushes();
            WireEvents();
            SyncControlsFromSettings();
            SyncFileSettings();
            SyncOutputRootText();
            UpdateQueueUi();
            RenderCurrentPage();

            UiTheme.ThemeChanged += OnThemeChanged;
        }

        public T Get<T>(string name) where T : class
        {
            return FindName(name) as T;
        }

        private TextBlock T(string name) { return Get<TextBlock>(name); }
        private Button B(string name) { return Get<Button>(name); }
        private CheckBox Chk(string name) { return Get<CheckBox>(name); }
        private ComboBox Cmb(string name) { return Get<ComboBox>(name); }
        private RadioButton Rad(string name) { return Get<RadioButton>(name); }
        internal ListBox QueueList { get { return Get<ListBox>("Queue"); } }
        internal Image SceneImage { get { return Get<Image>("Scene"); } }
        private Image SceneCrossfadeImage { get { return Get<Image>("SceneCrossfade"); } }
        internal Grid ViewportGrid { get { return Get<Grid>("Viewport"); } }
        private Polygon LassoPolygon { get { return Get<Polygon>("LassoTrace"); } }

        private bool IsChecked(string name)
        {
            ToggleButton tb = Get<ToggleButton>(name);
            return tb != null && tb.IsChecked == true;
        }

        private int SelectedIdx(string name)
        {
            ComboBox cb = Cmb(name);
            return cb != null ? cb.SelectedIndex : 0;
        }

        private void Show(string name, bool visible)
        {
            UIElement el = Get<UIElement>(name);
            if (el != null)
                el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Enable(string name, bool enabled)
        {
            UIElement el = Get<UIElement>(name);
            if (el != null)
                el.IsEnabled = enabled;
        }

        private void Click(string name, Action action)
        {
            Button btn = B(name);
            if (btn != null && action != null)
                btn.Click += delegate { action(); };
        }

        private void SetRadioGroup(string name, string groupName)
        {
            RadioButton rb = Rad(name);
            if (rb != null)
                rb.GroupName = groupName;
        }

        private void LoadEmbeddedLayout()
        {
            Assembly asm = typeof(ExtractorView).Assembly;
            Stream stream = asm.GetManifestResourceStream("ExtractorView.xaml");
            if (stream == null)
                throw new InvalidOperationException("未找到嵌入资源 ExtractorView.xaml。");

            UserControl loaded;
            using (stream)
            {
                loaded = (UserControl)XamlReader.Load(stream);
            }

            SetResourceReference(Control.BackgroundProperty, "DrawerSurfaceBg");
            SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
            AllowDrop = true;
            Focusable = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            INameScope loadedScope = NameScope.GetNameScope(loaded);
            object inner = loaded.Content;
            loaded.Content = null;
            Content = inner;
            if (loadedScope != null)
                NameScope.SetNameScope(this, loadedScope);
        }

        private void PopulateIcons()
        {
            SetSlotIcon("ToggleQueueIconSlot", "IconGeoSidebar", 14, "IconDefaultBrush");
            SetSlotIcon("ToggleParamsIconSlot", "IconGeoSettings", 14, "IconDefaultBrush");
            SetSlotIcon("RootIconSlot", "IconGeoFolder", 13, "IconMutedBrush");
            SetSlotIcon("EmptyIconSlot", "IconGeoArt", 30, "CanvasTextMutedBrush");
            SetSlotIcon("AdvancedChevronSlot", _advancedExpanded ? "IconGeoChevronDown" : "IconGeoChevronRight", 11, "IconMutedBrush");

            UiTheme.ConfigureIconButton(B("Add"), "IconGeoPlus", 14, "添加 PDF 文版", "Ctrl+O", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("QueueMoreBtn"), "IconGeoMore", 14, "更多队列操作", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Open"), "IconGeoExternal", 13, "打开输出目录", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Prev"), "IconGeoChevronLeft", 13, "上一页", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Next"), "IconGeoChevronRight", 13, "下一页", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Theme"), UiTheme.IsDark ? "IconGeoSun" : "IconGeoMoon", 13, "反转预览底色", null, "IconDefaultBrush");

            // Floating vertical tool rail icons (03-文版提取.png: Pointer + Box + Lasso + Click + Undo + Reset)
            UiTheme.ConfigureIconButton(B("ToolPan"), "IconGeoPointer", 16, "选择与平移", "H", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("CropKeys"), "IconGeoSelectKeys", 16, "框选键位", "K", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("CropLogo"), "IconGeoSelectLogo", 16, "框选 Logo", "L", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Exclude"), "IconGeoRectDelete", 16, "框选删除轮廓", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Lasso"), "IconGeoLassoDelete", 16, "套索删除轮廓", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Pick"), "IconGeoClickDelete", 16, "点选删除轮廓", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Undo"), "IconGeoUndo", 16, "撤销上一步", "Ctrl+Z", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Reset"), "IconGeoReset", 16, "恢复自动识别", null, "IconDefaultBrush");

            // Floating zoom pill icons
            UiTheme.ConfigureIconButton(B("Minus"), "IconGeoMinus", 13, "缩小画布", "Ctrl+-", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Plus"), "IconGeoPlus", 13, "放大画布", "Ctrl++", "IconDefaultBrush");
            UiTheme.ConfigureIconButton(B("Fit"), "IconGeoFitCanvas", 13, "适应画布", "Ctrl+0", "IconDefaultBrush");

            UpdateRunButtonVisual();
            UpdatePanelToggleVisuals();
            UpdateToolButtonActiveStates();
            UpdateToolRailDensity();
        }

        private void SetSlotIcon(string slotName, string geoKey, double size, string brushKey)
        {
            Border slot = Get<Border>(slotName);
            if (slot != null)
                slot.Child = UiTheme.BuildStrokeIcon(geoKey, size, brushKey);
        }

        private void UpdateCanvasPatternBrushes()
        {
            Color muted = UiTheme.ColorOf("CanvasTextMutedBrush");

            Rectangle pattern = Get<Rectangle>("Pattern");
            if (pattern != null)
            {
                Color dotColor = Color.FromArgb(46, muted.R, muted.G, muted.B); // plugin-lint: allow-canvas-color
                SolidColorBrush dotBrush = new SolidColorBrush(dotColor);
                dotBrush.Freeze();
                GeometryDrawing gd = new GeometryDrawing(dotBrush, null, new EllipseGeometry(new Point(11, 11), 0.9, 0.9));
                DrawingBrush db = new DrawingBrush(gd)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 22, 22),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, 22, 22),
                    ViewboxUnits = BrushMappingMode.Absolute
                };
                db.Freeze();
                pattern.Fill = db;
            }

            Rectangle checker = Get<Rectangle>("Checker");
            if (checker != null)
            {
                Color cellColor = Color.FromArgb(26, muted.R, muted.G, muted.B); // plugin-lint: allow-canvas-color
                SolidColorBrush cellBrush = new SolidColorBrush(cellColor);
                cellBrush.Freeze();
                GeometryDrawing gd = new GeometryDrawing(cellBrush, null, Geometry.Parse("M0,0 H12 V12 H0 Z M12,12 H24 V24 H12 Z"));
                DrawingBrush db = new DrawingBrush(gd)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 24, 24),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, 24, 24),
                    ViewboxUnits = BrushMappingMode.Absolute
                };
                db.Freeze();
                checker.Fill = db;
            }
        }

        private void OnThemeChanged(bool isDark)
        {
            if (_detached || Dispatcher.HasShutdownStarted)
                return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_detached) return;
                RefreshQueueThemeColors();
                UpdateCanvasPatternBrushes();
                UiTheme.ConfigureIconButton(B("Theme"), isDark ? "IconGeoSun" : "IconGeoMoon", 13, "反转预览底色", null, "IconDefaultBrush");
                _toolButtonsThemeDirty = true;
                UpdateToolButtonActiveStates();
                _artboardCache.Clear();
                if (_session.Plans.Count > 0 && _session.ViewMode != ExtractorViewMode.Source)
                    RefreshStyle(false);
            }));
        }

        private void WireEvents()
        {
            // Drag-and-drop scoped exclusively to this ExtractorView instance
            PreviewDragOver += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    bool canAccept = !_session.IsBusy && _session.CanAcceptFiles(files);
                    e.Effects = canAccept ? DragDropEffects.Copy : DragDropEffects.None;
                    Show("DropOverlay", canAccept);
                    e.Handled = true;
                }
            };
            PreviewDragLeave += delegate
            {
                Show("DropOverlay", false);
            };
            PreviewDrop += delegate(object s, DragEventArgs e)
            {
                Show("DropOverlay", false);
                if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                    return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (_session.IsBusy || !_session.CanAcceptFiles(files))
                    return;
                e.Handled = true;
                try
                {
                    AddFiles(files);
                }
                catch (Exception ex)
                {
                    ShowAlert("添加失败", ex.Message, ToastLevel.Error);
                }
            };

            // Queue bindings & events
            ListBox queue = QueueList;
            if (queue != null)
            {
                queue.ItemsSource = _session.Items;
                queue.SelectionChanged += delegate
                {
                    if (_syncing) return;
                    _session.SelectedItemIndex = queue.SelectedIndex;
                    _session.InvertPreview = false;
                    EndGesture();
                    SyncFileSettings();
                    LoadSelectedDocument(0, false, false);
                };
                queue.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    if (_session.IsBusy) return;
                    DependencyObject src = e.OriginalSource as DependencyObject;
                    FrameworkElement removeEl = FindAncestorByName(src, "Remove", queue);
                    if (removeEl != null)
                    {
                        e.Handled = true;
                        Item item = removeEl.DataContext as Item;
                        if (item != null) _session.RemoveItem(item);
                    }
                };
                queue.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.Key == Key.Delete && !_session.IsBusy)
                    {
                        Item item = queue.SelectedItem as Item;
                        if (item != null)
                        {
                            _session.RemoveItem(item);
                            e.Handled = true;
                        }
                    }
                };
            }

            // Collapsible panel / narrow overlay drawer toggles (160ms motion)
            Click("ToggleQueueBtn", delegate
            {
                if (IsQueueNarrowMode())
                {
                    SetQueuePanelOpen(!_queueOverlayOpen, true);
                }
                else
                {
                    bool next = !_session.IsQueuePanelOpen;
                    _userQueueOpen = next;
                    SetQueuePanelOpen(next, true);
                }
            });
            Click("ToggleParamsBtn", delegate
            {
                if (IsParamsNarrowMode())
                {
                    SetParamsPanelOpen(!_paramsOverlayOpen, true);
                }
                else
                {
                    bool next = !_session.IsParamsPanelOpen;
                    _userParamsOpen = next;
                    SetParamsPanelOpen(next, true);
                }
            });

            // Backdrop click closes narrow overlay drawers
            Border drawerBackdrop = Get<Border>("DrawerBackdrop");
            if (drawerBackdrop != null)
            {
                drawerBackdrop.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    CloseOverlayDrawers(true);
                    e.Handled = true;
                };
            }

            // Queue More (...) context menu: Add PDF / Add Folder / Remove Selected vs Clear Queue
            Button moreBtn = B("QueueMoreBtn");
            if (moreBtn != null)
            {
                moreBtn.Click += delegate
                {
                    ContextMenu cm = moreBtn.ContextMenu;
                    if (cm == null) return;
                    MenuItem miRemove = Get<MenuItem>("MenuRemoveSelected");
                    MenuItem miClear = Get<MenuItem>("MenuClearQueue");
                    if (miRemove != null) miRemove.IsEnabled = !_session.IsBusy && CurrentSelectedItem() != null;
                    if (miClear != null) miClear.IsEnabled = !_session.IsBusy && _session.ItemCount > 0;
                    cm.PlacementTarget = moreBtn;
                    cm.Placement = PlacementMode.Bottom;
                    cm.IsOpen = true;
                };
            }
            MenuItem miAddPdf = Get<MenuItem>("MenuAddPdf");
            if (miAddPdf != null) miAddPdf.Click += delegate { ChooseFiles(); };
            MenuItem miAddFolder = Get<MenuItem>("MenuAddFolder");
            if (miAddFolder != null) miAddFolder.Click += delegate { SelectFolder(false); };
            MenuItem miRemSel = Get<MenuItem>("MenuRemoveSelected");
            if (miRemSel != null)
            {
                miRemSel.Click += delegate
                {
                    if (_session.IsBusy) return;
                    Item sel = CurrentSelectedItem();
                    if (sel != null) _session.RemoveItem(sel);
                };
            }
            MenuItem miClrQ = Get<MenuItem>("MenuClearQueue");
            if (miClrQ != null)
            {
                miClrQ.Click += delegate
                {
                    if (_session.IsBusy || _session.ItemCount == 0) return;
                    _session.ClearQueue();
                };
            }

            // Collapsible advanced batch options row
            Click("AdvancedToggleBtn", delegate
            {
                _advancedExpanded = !_advancedExpanded;
                Show("AdvancedBatchPanel", _advancedExpanded);
                SetSlotIcon("AdvancedChevronSlot", _advancedExpanded ? "IconGeoChevronDown" : "IconGeoChevronRight", 11, "IconMutedBrush");
            });

            // Queue & output controls
            Click("Clear", delegate
            {
                if (_session.IsBusy || _session.ItemCount == 0) return;
                _session.ClearQueue();
            });
            Click("Add", ChooseFiles);
            Click("Browse", ChooseFiles);
            Click("Folder", delegate { SelectFolder(false); });
            Click("SetRoot", delegate { SelectFolder(true); });
            Click("Open", OpenOutputDirectory);
            Click("SaveDefaultsBtn", delegate { _session.SaveCurrentAsPluginDefaults(); });

            // Primary Export / Cancel button (and narrow fallback CompactExportBtn)
            Button runBtn = B("Run");
            if (runBtn != null)
            {
                runBtn.Click += async delegate { await TriggerPrimaryExportActionAsync(); };
            }
            Button compactExportBtn = B("CompactExportBtn");
            if (compactExportBtn != null)
            {
                compactExportBtn.Click += async delegate { await TriggerPrimaryExportActionAsync(); };
            }

            // Segmented view switcher (原页 | 键位图 | Logo)
            WireViewModeRadio("Source", ExtractorViewMode.Source);
            WireViewModeRadio("Keys", ExtractorViewMode.Keys);
            WireViewModeRadio("Logo", ExtractorViewMode.Logo);

            // Multi-page navigation & invert preview
            Click("Prev", delegate
            {
                if (_session.PageIndex > 0)
                {
                    _session.PageIndex--;
                    SavePreviewStateToCache();
                    RenderCurrentPage(false, true);
                }
            });
            Click("Next", delegate
            {
                if (_session.PageIndex + 1 < _session.Plans.Count)
                {
                    _session.PageIndex++;
                    SavePreviewStateToCache();
                    RenderCurrentPage(false, true);
                }
            });
            Click("Theme", delegate
            {
                _session.InvertPreview = !_session.InvertPreview;
                RefreshStyle(true);
            });

            // Floating vertical canvas tool rail
            Click("ToolPan", delegate { CancelTool(); UpdateActiveToolHint(); });
            Click("CropKeys", delegate { ChooseTool(ExtractorTool.CropKeys); });
            Click("CropLogo", delegate { ChooseTool(ExtractorTool.CropLogo); });
            Click("Exclude", delegate { ChooseTool(ExtractorTool.RectDelete); });
            Click("Lasso", delegate { ChooseTool(ExtractorTool.LassoDelete); });
            Click("Pick", delegate { ChooseTool(ExtractorTool.ClickDelete); });
            Click("Undo", Undo);
            Click("Reset", ResetCurrentPage);

            // Zoom pill
            Click("Plus", delegate { Zoom(_session.ZoomLevel * 1.3); });
            Click("Minus", delegate { Zoom(_session.ZoomLevel / 1.3); });
            Click("Fit", FitCanvas);

            // Batch parameters -> live update isolated to THIS session
            CheckBox smoothChk = Chk("Smooth");
            if (smoothChk != null)
            {
                smoothChk.Click += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.Smooth = smoothChk.IsChecked == true;
                    _session.ClearAllPreviewCaches();
                    LoadSelectedDocument(CurrentPageNumber(), _session.ViewMode == ExtractorViewMode.Logo, true);
                };
            }
            CheckBox splitChk = Chk("Split");
            if (splitChk != null)
            {
                splitChk.Click += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.SplitLogo = splitChk.IsChecked == true;
                    SyncFileSettings();
                    RenderCurrentPage(true, true);
                };
            }
            CheckBox foldersChk = Chk("Folders");
            if (foldersChk != null)
            {
                foldersChk.Click += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.Folders = foldersChk.IsChecked == true;
                };
            }
            CheckBox positionsChk = Chk("Positions");
            if (positionsChk != null)
            {
                positionsChk.Click += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.Positions = positionsChk.IsChecked == true;
                };
            }

            ComboBox pagesCmb = Cmb("Pages");
            if (pagesCmb != null)
            {
                pagesCmb.SelectionChanged += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.PageScope = Math.Max(0, Math.Min(3, pagesCmb.SelectedIndex));
                    _session.ClearAllPreviewCaches();
                    LoadSelectedDocument(0, false, true);
                };
            }
            ComboBox scaleCmb = Cmb("Scale");
            ComboBox compactScaleCmb = Cmb("CompactScale");
            if (scaleCmb != null)
            {
                scaleCmb.SelectionChanged += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    int idx = Math.Max(0, Math.Min(3, scaleCmb.SelectedIndex));
                    _session.BatchSettings.ScaleIndex = idx;
                    if (compactScaleCmb != null && compactScaleCmb.SelectedIndex != idx)
                    {
                        _syncing = true;
                        compactScaleCmb.SelectedIndex = idx;
                        _syncing = false;
                    }
                    RefreshScaleStatsOnly();
                };
            }
            if (compactScaleCmb != null)
            {
                compactScaleCmb.SelectionChanged += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    int idx = Math.Max(0, Math.Min(3, compactScaleCmb.SelectedIndex));
                    _session.BatchSettings.ScaleIndex = idx;
                    if (scaleCmb != null && scaleCmb.SelectedIndex != idx)
                    {
                        _syncing = true;
                        scaleCmb.SelectedIndex = idx;
                        _syncing = false;
                    }
                    RefreshScaleStatsOnly();
                };
            }
            ComboBox inkCmb = Cmb("Ink");
            if (inkCmb != null)
            {
                inkCmb.SelectionChanged += delegate
                {
                    if (_syncing || _session.IsBusy) return;
                    _session.BatchSettings.DefaultInkStyle = Math.Max(0, Math.Min(4, inkCmb.SelectedIndex));
                    _session.InvertPreview = false;
                    RefreshStyle(true);
                };
            }

            // Per-file color overrides
            ComboBox fileStyleCmb = Cmb("FileStyle");
            if (fileStyleCmb != null)
                fileStyleCmb.SelectionChanged += delegate { SavePerFileStyle(); };
            ComboBox logoStyleCmb = Cmb("LogoStyle");
            if (logoStyleCmb != null)
                logoStyleCmb.SelectionChanged += delegate { SavePerFileStyle(); };

            // Canvas mouse gestures (0ms direct drag, wheel zoom around cursor, pan, crop, box/lasso/click delete)
            WireCanvasGestures();

            // Scoped keyboard shortcuts (only active when this ExtractorView has keyboard focus)
            PreviewKeyDown += OnViewPreviewKeyDown;

            // Responsive narrow-pane / split-screen auto-collapse & vertical rail density
            Loaded += delegate { ApplyResponsivePanels(); UpdateToolRailDensity(); };
            SizeChanged += delegate { ApplyResponsivePanels(); UpdateToolRailDensity(); };
            Border board = Get<Border>("Board");
            if (board != null)
            {
                board.SizeChanged += delegate { UpdateToolRailDensity(); };
            }
        }

        private void WireViewModeRadio(string radioName, ExtractorViewMode mode)
        {
            RadioButton rb = Rad(radioName);
            if (rb == null) return;
            rb.Checked += delegate
            {
                if (_syncing) return;
                _session.ViewMode = mode;
                SavePreviewStateToCache();
                RenderCurrentPage(false, true);
            };
        }

        private void WireCanvasGestures()
        {
            Grid area = ViewportGrid;
            if (area == null) return;

            area.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (!_selecting && _session.Plans.Count > 0)
                {
                    Zoom(_session.ZoomLevel * (e.Delta > 0 ? 1.2 : 1.0 / 1.2), e.GetPosition(area));
                    e.Handled = true;
                }
            };

            area.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                Focus();
                if (_session.Plans.Count == 0) return;

                if (_session.ActiveTool != ExtractorTool.Pan)
                {
                    Begin(e.GetPosition(area));
                    e.Handled = true;
                    return;
                }
                if (e.ClickCount == 2)
                {
                    FitCanvas();
                    e.Handled = true;
                    return;
                }
                if (_session.ZoomLevel <= 1.0)
                    return;
                _panLast = e.GetPosition(area);
                _panning = true;
                area.CaptureMouse();
                e.Handled = true;
            };

            area.MouseMove += delegate(object s, MouseEventArgs e)
            {
                Point p = e.GetPosition(area);
                if (_selecting)
                    Drag(p);
                else if (_panning)
                {
                    Vector v = p - _panLast;
                    Move(v.X, v.Y);
                    _panLast = p;
                }
                else if (_session.ActiveTool == ExtractorTool.ClickDelete && _session.Plans.Count > 0)
                {
                    Hover(p);
                }
            };

            area.MouseLeave += delegate { Show("Highlight", false); };

            area.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_selecting)
                    Finish(e.GetPosition(area));
                else if (_panning)
                {
                    _panning = false;
                    area.ReleaseMouseCapture();
                }
            };

            area.LostMouseCapture += delegate
            {
                _panning = false;
                if (_selecting) EndGesture();
            };
        }

        private void OnViewPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_session.IsBusy)
            {
                if (e.Key == Key.Escape)
                {
                    _session.CancelWork();
                    e.Handled = true;
                }
                return;
            }

            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.Z)
                {
                    EndGesture();
                    Undo();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.O)
                {
                    ChooseFiles();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.D0 || e.Key == Key.NumPad0)
                {
                    if (_session.Plans.Count > 0) FitCanvas();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.OemPlus || e.Key == Key.Add)
                {
                    if (_session.Plans.Count > 0) Zoom(_session.ZoomLevel * 1.3);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
                {
                    if (_session.Plans.Count > 0) Zoom(_session.ZoomLevel / 1.3);
                    e.Handled = true;
                    return;
                }
                return;
            }

            if (e.Key == Key.Escape)
            {
                if (_queueOverlayOpen || _paramsOverlayOpen)
                {
                    CloseOverlayDrawers(true);
                    e.Handled = true;
                    return;
                }
                if (_session.ActiveTool != ExtractorTool.Pan)
                {
                    CancelTool();
                    if (_session.ViewMode == ExtractorViewMode.Source)
                        UpdateSourceStatsText();
                    else
                        RefreshStyle();
                    UpdateActiveToolHint();
                    e.Handled = true;
                }
                return;
            }

            // Ignore bare-letter tool shortcuts if typing in a text input or dropdown is open
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.OriginalSource is TextBoxBase || e.OriginalSource is PasswordBox)
                return;
            if (_session.Plans.Count == 0)
                return;

            if (e.Key == Key.H)
            {
                CancelTool();
                UpdateActiveToolHint();
                e.Handled = true;
            }
            else if (e.Key == Key.K && _session.ViewMode == ExtractorViewMode.Source)
            {
                ChooseTool(ExtractorTool.CropKeys);
                e.Handled = true;
            }
            else if (e.Key == Key.L && _session.ViewMode == ExtractorViewMode.Source)
            {
                Button cropLogo = B("CropLogo");
                if (cropLogo != null && cropLogo.IsEnabled)
                {
                    ChooseTool(ExtractorTool.CropLogo);
                    e.Handled = true;
                }
            }
        }

        // ==================== Collapsible Panels & Pane-Local Narrow Overlay Drawers ====================

        private bool IsParamsNarrowMode()
        {
            double w = ActualWidth;
            return w > 10 && w < 910;
        }

        private bool IsQueueNarrowMode()
        {
            double w = ActualWidth;
            return w > 10 && w < 680;
        }

        private double ResolveDockedQueueWidth()
        {
            double w = ActualWidth;
            if (w > 10 && w < 1060)
                return QueueCompactDockWidth;
            return QueueExpandedWidth;
        }

        private void MountQueueTo(bool overlay)
        {
            Border panel = Get<Border>("QueuePanel");
            Border dockHost = Get<Border>("QueueDockHost");
            ContentControl drawerHost = Get<ContentControl>("QueueDrawerHost");
            if (panel == null || dockHost == null || drawerHost == null) return;

            if (overlay)
            {
                if (ReferenceEquals(dockHost.Child, panel))
                    dockHost.Child = null;
                if (!ReferenceEquals(drawerHost.Content, panel))
                    drawerHost.Content = panel;
                panel.Visibility = Visibility.Visible;
                panel.Opacity = 1.0;
            }
            else
            {
                if (ReferenceEquals(drawerHost.Content, panel))
                    drawerHost.Content = null;
                if (!ReferenceEquals(dockHost.Child, panel))
                    dockHost.Child = panel;
            }
        }

        private void MountParamsTo(bool overlay)
        {
            Border panel = Get<Border>("ParamsPanel");
            Border dockHost = Get<Border>("ParamsDockHost");
            ContentControl drawerHost = Get<ContentControl>("ParamsDrawerHost");
            if (panel == null || dockHost == null || drawerHost == null) return;

            if (overlay)
            {
                if (ReferenceEquals(dockHost.Child, panel))
                    dockHost.Child = null;
                if (!ReferenceEquals(drawerHost.Content, panel))
                    drawerHost.Content = panel;
                panel.Visibility = Visibility.Visible;
                panel.Opacity = 1.0;
            }
            else
            {
                if (ReferenceEquals(drawerHost.Content, panel))
                    drawerHost.Content = null;
                if (!ReferenceEquals(dockHost.Child, panel))
                    dockHost.Child = panel;
            }
        }

        private void UpdateOverlayDrawerGeometry()
        {
            double paneW = ActualWidth > 10 ? ActualWidth : 640.0;
            double maxDrawerW = Math.Max(180.0, paneW - 24.0);
            Border qFrame = Get<Border>("QueueDrawerFrame");
            if (qFrame != null) qFrame.Width = Math.Min(QueueExpandedWidth + 8.0, maxDrawerW);
            Border pFrame = Get<Border>("ParamsDrawerFrame");
            if (pFrame != null) pFrame.Width = Math.Min(ParamsExpandedWidth + 8.0, maxDrawerW);
        }

        private void SyncOverlayVisibility(bool animate)
        {
            Grid layer = Get<Grid>("DrawerOverlayLayer");
            Border qFrame = Get<Border>("QueueDrawerFrame");
            Border pFrame = Get<Border>("ParamsDrawerFrame");
            bool any = _queueOverlayOpen || _paramsOverlayOpen;
            if (layer == null) return;

            UpdateOverlayDrawerGeometry();
            layer.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

            if (qFrame != null)
            {
                qFrame.Visibility = _queueOverlayOpen ? Visibility.Visible : Visibility.Collapsed;
                if (_queueOverlayOpen && animate)
                    UiMotion.AnimateDrawerSlideIn(qFrame, -20.0, UiMotion.DrawerSlideMs);
            }
            if (pFrame != null)
            {
                pFrame.Visibility = _paramsOverlayOpen ? Visibility.Visible : Visibility.Collapsed;
                if (_paramsOverlayOpen && animate)
                    UiMotion.AnimateDrawerSlideIn(pFrame, 20.0, UiMotion.DrawerSlideMs);
            }
        }

        private void CloseOverlayDrawers(bool animate)
        {
            bool changed = _queueOverlayOpen || _paramsOverlayOpen;
            if (!changed) return;

            if (_queueOverlayOpen)
            {
                _queueOverlayOpen = false;
                if (IsQueueNarrowMode()) _session.IsQueuePanelOpen = false;
            }
            if (_paramsOverlayOpen)
            {
                _paramsOverlayOpen = false;
                if (IsParamsNarrowMode()) _session.IsParamsPanelOpen = false;
            }
            SyncOverlayVisibility(animate);
            UpdatePanelToggleVisuals();
            UpdateCompactScaleVisibility();
        }

        public void SetQueuePanelOpen(bool open, bool animate = true)
        {
            if (IsQueueNarrowMode())
            {
                if (open && _paramsOverlayOpen)
                {
                    // Narrow overlay drawers are mutually exclusive
                    _paramsOverlayOpen = false;
                    _session.IsParamsPanelOpen = false;
                }
                _queueOverlayOpen = open;
                _session.IsQueuePanelOpen = open;

                // Keep docked column collapsed so canvas never shifts
                ColumnDefinition qCol = Get<ColumnDefinition>("QueueColumn");
                Border qDock = Get<Border>("QueueDockHost");
                if (qCol != null) qCol.Width = new GridLength(0);
                if (qDock != null) qDock.Visibility = Visibility.Collapsed;

                MountQueueTo(true);
                SyncOverlayVisibility(animate);
                UpdatePanelToggleVisuals();
                UpdateCompactScaleVisibility();
                return;
            }

            _queueOverlayOpen = false;
            MountQueueTo(false);
            SyncOverlayVisibility(false);

            _session.IsQueuePanelOpen = open;
            ColumnDefinition col = Get<ColumnDefinition>("QueueColumn");
            Border host = Get<Border>("QueueDockHost");
            int duration = animate ? UiMotion.PanelCollapseMs : 0;
            UiMotion.AnimatePanelToggle(host, col, ResolveDockedQueueWidth(), open, duration, null);
            UpdatePanelToggleVisuals();
        }

        public void SetParamsPanelOpen(bool open, bool animate = true)
        {
            if (IsParamsNarrowMode())
            {
                if (open && _queueOverlayOpen)
                {
                    // Narrow overlay drawers are mutually exclusive
                    _queueOverlayOpen = false;
                    _session.IsQueuePanelOpen = false;
                }
                _paramsOverlayOpen = open;
                _session.IsParamsPanelOpen = open;

                // Keep docked column collapsed so canvas never shifts
                ColumnDefinition pCol = Get<ColumnDefinition>("ParamsColumn");
                Border pDock = Get<Border>("ParamsDockHost");
                if (pCol != null) pCol.Width = new GridLength(0);
                if (pDock != null) pDock.Visibility = Visibility.Collapsed;

                MountParamsTo(true);
                SyncOverlayVisibility(animate);
                UpdatePanelToggleVisuals();
                UpdateCompactScaleVisibility();
                return;
            }

            _paramsOverlayOpen = false;
            MountParamsTo(false);
            SyncOverlayVisibility(false);

            _session.IsParamsPanelOpen = open;
            ColumnDefinition col = Get<ColumnDefinition>("ParamsColumn");
            Border host = Get<Border>("ParamsDockHost");
            int duration = animate ? UiMotion.PanelCollapseMs : 0;
            UiMotion.AnimatePanelToggle(host, col, ParamsExpandedWidth, open, duration, null);
            UpdatePanelToggleVisuals();
            UpdateCompactScaleVisibility();
        }

        private void ApplyResponsivePanels()
        {
            double w = ActualWidth;
            if (w <= 10) return;

            if (w < 910)
            {
                // Params switches to collapsed + overlay drawer when < 910
                ColumnDefinition pCol = Get<ColumnDefinition>("ParamsColumn");
                Border pDock = Get<Border>("ParamsDockHost");
                if (pCol != null) pCol.Width = new GridLength(0);
                if (pDock != null) pDock.Visibility = Visibility.Collapsed;
                if (!_paramsOverlayOpen)
                    _session.IsParamsPanelOpen = false;
                MountParamsTo(true);

                if (w < 680)
                {
                    // Queue also switches to collapsed + overlay drawer when < 680
                    ColumnDefinition qCol = Get<ColumnDefinition>("QueueColumn");
                    Border qDock = Get<Border>("QueueDockHost");
                    if (qCol != null) qCol.Width = new GridLength(0);
                    if (qDock != null) qDock.Visibility = Visibility.Collapsed;
                    if (!_queueOverlayOpen)
                        _session.IsQueuePanelOpen = false;
                    MountQueueTo(true);
                }
                else
                {
                    // Between 680..910: Queue docks inline at compact width (192)
                    if (_queueOverlayOpen)
                        _queueOverlayOpen = false;
                    MountQueueTo(false);
                    if (_userQueueOpen && !_session.IsQueuePanelOpen)
                        SetQueuePanelOpen(true, false);
                    else if (_session.IsQueuePanelOpen)
                    {
                        ColumnDefinition qCol = Get<ColumnDefinition>("QueueColumn");
                        if (qCol != null) qCol.Width = new GridLength(ResolveDockedQueueWidth());
                    }
                }
                SyncOverlayVisibility(false);
            }
            else if (w >= 940)
            {
                // Restore user-chosen docked panels cleanly without leaving overlay mounted
                _queueOverlayOpen = false;
                _paramsOverlayOpen = false;
                MountQueueTo(false);
                MountParamsTo(false);
                SyncOverlayVisibility(false);

                if (_userQueueOpen && !_session.IsQueuePanelOpen)
                    SetQueuePanelOpen(true, false);
                else if (_session.IsQueuePanelOpen)
                {
                    ColumnDefinition qCol = Get<ColumnDefinition>("QueueColumn");
                    Border qDock = Get<Border>("QueueDockHost");
                    if (qCol != null) qCol.Width = new GridLength(ResolveDockedQueueWidth());
                    if (qDock != null) qDock.Visibility = Visibility.Visible;
                }

                if (_userParamsOpen && !_session.IsParamsPanelOpen)
                    SetParamsPanelOpen(true, false);
                else if (_session.IsParamsPanelOpen)
                {
                    ColumnDefinition pCol = Get<ColumnDefinition>("ParamsColumn");
                    Border pDock = Get<Border>("ParamsDockHost");
                    if (pCol != null) pCol.Width = new GridLength(ParamsExpandedWidth);
                    if (pDock != null) pDock.Visibility = Visibility.Visible;
                }
            }
            else
            {
                // Hysteresis band [910..940): update docked queue width if docked
                if (!_queueOverlayOpen && _session.IsQueuePanelOpen)
                {
                    ColumnDefinition qCol = Get<ColumnDefinition>("QueueColumn");
                    if (qCol != null) qCol.Width = new GridLength(ResolveDockedQueueWidth());
                }
                UpdateOverlayDrawerGeometry();
            }

            UpdatePanelToggleVisuals();
            UpdateCompactScaleVisibility();
            UpdateToolRailDensity();
        }

        private static readonly string[] ToolRailButtonNames = new string[]
        {
            "ToolPan", "CropKeys", "CropLogo", "Exclude", "Lasso", "Pick", "Undo", "Reset"
        };

        private void UpdateToolRailDensity()
        {
            Border board = Get<Border>("Board");
            Border rail = Get<Border>("CanvasToolRail");
            if (rail == null) return;

            double boardH = (board != null && board.ActualHeight > 10)
                ? board.ActualHeight
                : Math.Max(0, ActualHeight - 60);

            bool compactH = boardH > 10 && boardH < 320;
            double btnSize = compactH ? 28.0 : 34.0;
            double marginBottom = compactH ? 4.0 : 8.0;

            rail.Margin = compactH ? new Thickness(10, 6, 0, 12) : new Thickness(14, 0, 0, 18);
            rail.MaxHeight = boardH > 24 ? Math.Max(120, boardH - (compactH ? 16 : 36)) : double.PositiveInfinity;

            for (int i = 0; i < ToolRailButtonNames.Length; i++)
            {
                Button btn = B(ToolRailButtonNames[i]);
                if (btn == null) continue;
                btn.Width = btnSize;
                btn.Height = btnSize;
                btn.Margin = i == ToolRailButtonNames.Length - 1
                    ? new Thickness(0)
                    : new Thickness(0, 0, 0, marginBottom);
            }

            double paneW = ActualWidth;
            bool veryNarrow = paneW > 10 && paneW < 490;
            TextBlock qTxt = T("ToggleQueueText");
            if (qTxt != null) qTxt.Visibility = veryNarrow ? Visibility.Collapsed : Visibility.Visible;
            TextBlock pTxt = T("ToggleParamsText");
            if (pTxt != null) pTxt.Visibility = veryNarrow ? Visibility.Collapsed : Visibility.Visible;

            StackPanel footerStatus = Get<StackPanel>("FooterStatusHost");
            if (footerStatus != null)
            {
                TextBlock st = T("Status");
                bool showStatus = _session.IsBusy || (st != null && !string.IsNullOrEmpty(st.Text));
                footerStatus.Visibility = showStatus ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdatePanelToggleVisuals()
        {
            bool narrowQ = IsQueueNarrowMode();
            bool narrowP = IsParamsNarrowMode();

            Button qBtn = B("ToggleQueueBtn");
            if (qBtn != null)
            {
                qBtn.Tag = _session.IsQueuePanelOpen ? "Active" : null;
                qBtn.Visibility = (narrowQ || !_session.IsQueuePanelOpen) ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetName(qBtn, _session.IsQueuePanelOpen ? "收起文件队列" : "展开文件队列");
            }
            Button pBtn = B("ToggleParamsBtn");
            if (pBtn != null)
            {
                pBtn.Tag = _session.IsParamsPanelOpen ? "Active" : null;
                pBtn.Visibility = (narrowP || !_session.IsParamsPanelOpen) ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetName(pBtn, _session.IsParamsPanelOpen ? "收起参数列" : "展开参数列");
            }
        }

        private void UpdateCompactScaleVisibility()
        {
            // Keep export action always reachable when params column is collapsed (Section 04)
            bool paramsDockedVisible = _session.IsParamsPanelOpen && !IsParamsNarrowMode();
            Button compactExport = B("CompactExportBtn");
            if (compactExport != null)
            {
                compactExport.Visibility = paramsDockedVisible ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        // ==================== Queue & Settings Synchronization ====================

        public void AddFiles(string[] paths)
        {
            try
            {
                _session.AddFiles(paths);
            }
            catch (Exception ex)
            {
                ShowAlert("添加失败", ex.Message, ToastLevel.Error);
            }
        }

        internal void OnQueueItemsAdded(int previousCount, int added)
        {
            if (added > 0)
            {
                _banner.Hide();
                ClearAddButtonErrorState();
                ListBox queue = QueueList;
                if (queue != null && _session.SelectedItemIndex >= 0 && _session.SelectedItemIndex < _session.Items.Count)
                {
                    queue.SelectedIndex = _session.SelectedItemIndex;
                    queue.ScrollIntoView(queue.SelectedItem);
                }
                TextBlock st = T("Status");
                if (st != null) st.Text = "";
            }
            UpdateQueueUi();
        }

        internal void OnQueueItemRemoved(int removedIndex)
        {
            ListBox queue = QueueList;
            if (queue != null)
            {
                if (_session.Items.Count == 0)
                {
                    queue.SelectedIndex = -1;
                }
                else if (queue.SelectedIndex < 0 || queue.SelectedIndex >= _session.Items.Count)
                {
                    queue.SelectedIndex = Math.Min(removedIndex, _session.Items.Count - 1);
                }
            }
            SyncFileSettings();
            UpdateQueueUi();
            if (_session.Items.Count == 0)
            {
                _loadedFilePath = "";
                _artboardCache.Clear();
                RenderCurrentPage(false, false);
            }
        }

        internal void OnQueueCleared()
        {
            ListBox queue = QueueList;
            if (queue != null)
                queue.SelectedIndex = -1;
            CancelDelayedLoadingOverlay();
            _loadingOverlay.Hide();
            _loadedFilePath = "";
            _artboardCache.Clear();
            SyncFileSettings();
            UpdateQueueUi();
            RenderCurrentPage(false, false);
        }

        internal void SyncControlsFromSettings()
        {
            _syncing = true;
            try
            {
                ExtractorBatchSettings cfg = _session.BatchSettings;
                CheckBox smooth = Chk("Smooth");
                if (smooth != null) smooth.IsChecked = cfg.Smooth;
                CheckBox split = Chk("Split");
                if (split != null) split.IsChecked = cfg.SplitLogo;
                CheckBox folders = Chk("Folders");
                if (folders != null) folders.IsChecked = cfg.Folders;
                CheckBox positions = Chk("Positions");
                if (positions != null) positions.IsChecked = cfg.Positions;

                ComboBox pages = Cmb("Pages");
                if (pages != null) pages.SelectedIndex = Math.Max(0, Math.Min(3, cfg.PageScope));
                ComboBox scale = Cmb("Scale");
                if (scale != null) scale.SelectedIndex = cfg.ScaleIndex;
                ComboBox compactScale = Cmb("CompactScale");
                if (compactScale != null) compactScale.SelectedIndex = cfg.ScaleIndex;
                ComboBox ink = Cmb("Ink");
                if (ink != null) ink.SelectedIndex = Math.Max(0, Math.Min(4, cfg.DefaultInkStyle));
            }
            finally
            {
                _syncing = false;
            }
            SyncFileSettings();
            SyncOutputRootText();
        }

        internal void SyncFileSettings()
        {
            Item item = CurrentSelectedItem();
            _syncing = true;
            try
            {
                bool canEdit = item != null && !_session.IsBusy;
                Enable("FileSettings", canEdit);
                Enable("LogoStyle", _session.BatchSettings.SplitLogo && canEdit);
                Enable("Positions", _session.BatchSettings.SplitLogo && !_session.IsBusy);

                TextBlock styleName = T("StyleName");
                if (styleName != null)
                    styleName.Text = item == null ? "" : item.Label;

                ComboBox fs = Cmb("FileStyle");
                if (fs != null) fs.SelectedIndex = item == null ? 0 : item.Style + 1;
                ComboBox ls = Cmb("LogoStyle");
                if (ls != null) ls.SelectedIndex = item == null ? 0 : item.LogoStyle;
            }
            finally
            {
                _syncing = false;
            }
        }

        private void SavePerFileStyle()
        {
            Item item = CurrentSelectedItem();
            if (item == null || _syncing || _session.IsBusy)
                return;
            _session.InvertPreview = false;
            item.Style = SelectedIdx("FileStyle") - 1;
            item.LogoStyle = SelectedIdx("LogoStyle");
            item.Set(item.Status == "已完成" ? "待导出" : item.Status);
            RefreshStyle(true);
        }

        internal void SyncOutputRootText()
        {
            TextBlock rootText = T("Root");
            if (rootText == null) return;
            string full = _session.OutputRoot ?? "";
            string display = FormatMiddleTruncatedPath(full, 24);
            rootText.Text = display;
            rootText.ToolTip = full;
            Button setRootBtn = B("SetRoot");
            if (setRootBtn != null)
                setRootBtn.ToolTip = "点击更改输出目录\n" + full;

            Button openBtn = B("Open");
            if (openBtn != null)
            {
                bool hasResultDir = !string.IsNullOrWhiteSpace(_session.LastOutputDir) && Directory.Exists(_session.LastOutputDir);
                openBtn.Visibility = hasResultDir ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static string FormatMiddleTruncatedPath(string fullPath, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
                return "输出目录";
            string trimmed = fullPath.Trim();
            if (trimmed.Length <= maxChars)
                return trimmed;
            try
            {
                string leaf = System.IO.Path.GetFileName(trimmed.TrimEnd('\\', '/'));
                string rootPart = System.IO.Path.GetPathRoot(trimmed) ?? "";
                if (!string.IsNullOrEmpty(leaf))
                {
                    string candidate = rootPart + "…\\" + leaf;
                    if (candidate.Length <= maxChars + 6)
                        return candidate;
                }
            }
            catch { }
            int keepTail = Math.Max(8, maxChars / 2);
            int keepHead = Math.Max(4, maxChars - keepTail - 1);
            return trimmed.Substring(0, keepHead) + "…" + trimmed.Substring(trimmed.Length - keepTail);
        }

        internal void UpdateQueueUi()
        {
            SyncOutputRootText();
            TextBlock countText = T("Count");
            if (countText != null) countText.Text = _session.ItemCount.ToString();
            Show("NoFile", _session.ItemCount == 0);
            Enable("Clear", !_session.IsBusy && _session.ItemCount > 0);
            UpdateRunButtonVisual();
        }

        private void UpdateRunButtonVisual()
        {
            Button runBtn = B("Run");
            TextBlock actionText = T("ActionText");
            Border iconSlot = Get<Border>("RunIconSlot");
            Button compactBtn = B("CompactExportBtn");
            TextBlock compactText = T("CompactExportText");
            if (runBtn == null || actionText == null) return;

            if (_session.IsBusy)
            {
                Style dangerLg = UiTheme.StyleOf("DangerButtonLarge");
                if (dangerLg != null) runBtn.Style = dangerLg;
                bool canStop = _session.ActiveBatch == null || !_session.ActiveBatch.Stop;
                runBtn.IsEnabled = canStop;
                string label = (_session.ActiveBatch != null && _session.ActiveBatch.Stop) ? "停止中…" : "停止导出";
                actionText.Text = label;
                if (iconSlot != null)
                {
                    iconSlot.Visibility = Visibility.Visible;
                    iconSlot.Child = UiFeedback.CreateSpinner(14, "TextOnDangerBrush", 1.8);
                }
                if (compactBtn != null) compactBtn.IsEnabled = canStop;
                if (compactText != null) compactText.Text = label;
            }
            else
            {
                Style primary = UiTheme.StyleOf("PrimaryButton");
                if (primary != null) runBtn.Style = primary;

                bool hasFiles = _session.ItemCount > 0;
                bool blocked = _session.HasBlockingMissingFields && !hasFiles;
                runBtn.IsEnabled = !blocked;
                actionText.Text = "导出文版";
                runBtn.ToolTip = hasFiles
                    ? ("导出队列中的 " + _session.ItemCount + " 份文版")
                    : "当前队列为空，点击后说明原因或添加 PDF 文版";
                if (iconSlot != null)
                {
                    iconSlot.Child = null;
                    iconSlot.Visibility = Visibility.Collapsed;
                }
                if (compactBtn != null) compactBtn.IsEnabled = !blocked;
                if (compactText != null) compactText.Text = "导出文版";
            }
        }

        private async Task TriggerPrimaryExportActionAsync()
        {
            if (_session.IsBusy)
            {
                _session.CancelWork();
                return;
            }
            if (_session.ItemCount == 0)
            {
                _banner.Show("当前没有可导出的 PDF 文版，请先添加或拖入文件。", ToastLevel.Warning, "选择 PDF", ChooseFiles, true);
                return;
            }
            await RunExportInteractiveAsync();
        }

        internal void RefreshQueueThemeColors()
        {
            for (int i = 0; i < _session.Items.Count; i++)
                _session.Items[i].RefreshTint();
        }

        internal void ApplyPrefillVisuals(IList<string> prefilledFields, IList<string> missingFields, string message)
        {
            Border aiBanner = Get<Border>("AiPrefillBanner");
            TextBlock aiText = T("AiPrefillText");
            if (aiBanner != null)
            {
                bool hasPrefill = prefilledFields != null && prefilledFields.Count > 0;
                aiBanner.Visibility = hasPrefill ? Visibility.Visible : Visibility.Collapsed;
                if (hasPrefill && aiText != null)
                {
                    aiText.Text = "AI 已预填：" + string.Join("、", prefilledFields.Select(FormatPrefillFieldName).ToArray());
                }
            }

            if (missingFields != null && missingFields.Count > 0)
            {
                Button addBtn = B("Add");
                if (addBtn != null)
                {
                    addBtn.Tag = "Error";
                    UiMotion.Shake(addBtn);
                }
                _banner.Show(
                    string.IsNullOrEmpty(message) ? "请先添加至少一份 PDF 文版后再执行导出。" : message,
                    ToastLevel.Warning,
                    "添加 PDF",
                    ChooseFiles,
                    true);
            }
            else
            {
                ClearAddButtonErrorState();
                _banner.Hide();
            }

            UpdateRunButtonVisual();
        }

        private static string FormatPrefillFieldName(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "";
            string k = key.Trim().ToLowerInvariant();
            if (k == "scale") return "导出倍率";
            if (k == "page" || k == "pagescope") return "页面范围";
            if (k == "style" || k == "ink") return "键位配色";
            if (k == "smooth") return "平滑描边";
            if (k == "splitlogo" || k == "split") return "单独导出 Logo";
            if (k == "folders") return "按文件建目录";
            if (k == "positions") return "Logo 坐标";
            if (k == "outputroot" || k == "outputdir") return "输出目录";
            if (k == "files" || k == "paths") return "PDF 文版";
            return key;
        }

        private void ClearAddButtonErrorState()
        {
            Button addBtn = B("Add");
            if (addBtn != null && object.Equals(addBtn.Tag, "Error"))
                addBtn.Tag = null;
        }

        internal void OnSessionActivated()
        {
            RefreshQueueThemeColors();
            UpdateRunButtonVisual();
            UpdatePanelToggleVisuals();
        }

        // ==================== Document Loading & Preview Rendering ====================

        private Item CurrentSelectedItem()
        {
            ListBox queue = QueueList;
            if (queue != null && queue.SelectedItem is Item)
                return queue.SelectedItem as Item;
            return _session.SelectedItem;
        }

        private int CurrentPageNumber()
        {
            if (_session.Plans.Count > 0 && _session.PageIndex >= 0 && _session.PageIndex < _session.Plans.Count)
                return _session.Plans[_session.PageIndex].Number;
            return 0;
        }

        private void SavePreviewStateToCache()
        {
            Item item = CurrentSelectedItem();
            if (item != null && _session.Plans.Count > 0)
                _session.UpdateCachedPreviewState(item.File, _session.PageIndex, _session.ViewMode);
        }

        private void ScheduleDelayedLoadingOverlay(int ticket, string message, int delayMs)
        {
            CancelDelayedLoadingOverlay();
            if (delayMs <= 0)
            {
                if (ticket == _session.CurrentLoadTicket && !_detached)
                    _loadingOverlay.Show(message);
                return;
            }
            _delayedLoadingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
            _delayedLoadingTimer.Tick += delegate
            {
                CancelDelayedLoadingOverlay();
                if (ticket == _session.CurrentLoadTicket && _session.IsLoadingDocument && !_detached)
                    _loadingOverlay.Show(message);
            };
            _delayedLoadingTimer.Start();
        }

        private void CancelDelayedLoadingOverlay()
        {
            if (_delayedLoadingTimer != null)
            {
                _delayedLoadingTimer.Stop();
                _delayedLoadingTimer = null;
            }
        }

        internal async void LoadSelectedDocument(int keepPageNumber, bool showLogo, bool forceReload)
        {
            int ticket = _session.NextLoadTicket();
            Item item = CurrentSelectedItem();
            CancelDelayedLoadingOverlay();

            if (item == null)
            {
                _session.Plans = new List<Plan>();
                _session.PageIndex = 0;
                _session.IsLoadingDocument = false;
                _loadedFilePath = "";
                _artboardCache.Clear();
                _loadingOverlay.Hide();
                RenderCurrentPage(false, false);
                return;
            }

            // Fast path: reuse isolated per-file cached preview when settings and regions are untouched
            ExtractorCachedPreview cached;
            if (!forceReload && _session.TryGetCachedPreview(item.File, out cached))
            {
                _session.Plans = cached.Plans;
                _loadedFilePath = item.File;
                int targetIdx = keepPageNumber != 0
                    ? cached.Plans.FindIndex(p => p.Number == keepPageNumber)
                    : cached.LastPageIndex;
                if (targetIdx < 0 || targetIdx >= cached.Plans.Count)
                    targetIdx = Math.Max(0, cached.Plans.FindIndex(p => p.Keys != null));
                _session.PageIndex = targetIdx;

                Plan currentPlan = cached.Plans[targetIdx];
                ExtractorViewMode desiredMode = showLogo && currentPlan.Logo != null && _session.BatchSettings.SplitLogo
                    ? ExtractorViewMode.Logo
                    : (currentPlan.Keys == null ? ExtractorViewMode.Source : cached.LastViewMode);
                if (desiredMode == ExtractorViewMode.Logo && (currentPlan.Logo == null || !_session.BatchSettings.SplitLogo))
                    desiredMode = currentPlan.Keys != null ? ExtractorViewMode.Keys : ExtractorViewMode.Source;

                SetViewModeSilent(desiredMode);
                _session.IsLoadingDocument = false;
                _loadingOverlay.Hide();
                RenderCurrentPage(false, true);
                return;
            }

            // Double-buffered background parse: keep current preview live (ZERO blank/empty/loading flash!)
            // when re-parsing the same loaded file (e.g. toggling 平滑描边, changing 页面范围, region crop/undo)
            // or switching between files in the queue.
            bool hasLivePreview = _session.Plans.Count > 0 && SceneImage != null && SceneImage.Source != null;
            bool sameFileReload = hasLivePreview && string.Equals(_loadedFilePath, item.File, StringComparison.OrdinalIgnoreCase);

            _session.IsLoadingDocument = true;

            int pageScope = _session.BatchSettings.PageScope;
            bool smooth = _session.BatchSettings.Smooth;
            Dictionary<int, Selection> regionsSnapshot = new Dictionary<int, Selection>(item.Regions);
            string filePath = item.File;

            TextBlock prompt = T("Prompt");
            TextBlock sub = T("Sub");
            if (!hasLivePreview)
            {
                _session.Plans = new List<Plan>();
                _session.PageIndex = 0;
                RenderCurrentPage(false, false);
                if (prompt != null) prompt.Text = "正在读取文版…";
                if (sub != null) { sub.Text = "正在识别键位轮廓与客户 Logo"; sub.Visibility = Visibility.Visible; }
                Show("Browse", false);
                ScheduleDelayedLoadingOverlay(ticket, "正在解析 " + System.IO.Path.GetFileName(filePath) + "…", 160);
            }
            else
            {
                // Only show loading overlay if background parse takes noticeably long (>320ms on same file, >240ms on new file)
                ScheduleDelayedLoadingOverlay(
                    ticket,
                    "正在解析 " + System.IO.Path.GetFileName(filePath) + "…",
                    sameFileReload ? 340 : 240);
            }

            try
            {
                List<Plan> found = new List<Plan>();
                await Task.Run(delegate
                {
                    if (ticket != _session.CurrentLoadTicket)
                        return;
                    Pdf.Process(
                        filePath,
                        pageScope,
                        smooth,
                        delegate(int n, Art a) { },
                        delegate(int n, string s) { },
                        regionsSnapshot,
                        delegate(int n, IntPtr ptr, Art a, string why)
                        {
                            if (ticket != _session.CurrentLoadTicket)
                                throw new OperationCanceledException();
                            Selection edit;
                            regionsSnapshot.TryGetValue(n, out edit);
                            Plan p = a == null
                                ? new Plan { Number = n, Type = why }
                                : Plan.Read(a, n, edit == null ? null : edit.Omit);
                            p.Original = Pdf.Preview(ptr, found.Count < 6 ? 2000 : 800);
                            found.Add(p);
                        });
                });

                if (ticket != _session.CurrentLoadTicket || _detached)
                    return;

                CancelDelayedLoadingOverlay();
                _artboardCache.Clear();
                _session.Plans = found;
                _loadedFilePath = filePath;
                int idx = Math.Max(0, found.FindIndex(p => keepPageNumber != 0 ? p.Number == keepPageNumber : p.Keys != null));
                _session.PageIndex = idx;

                if (!_session.IsBusy)
                {
                    int keyPages = found.Count(p => p.Keys != null);
                    item.Set(keyPages > 0 ? ("可导出 · " + keyPages + " 页") : "无键位 · 查看原页");
                }

                ExtractorViewMode initialMode = ExtractorViewMode.Keys;
                if (found.Count > 0)
                {
                    Plan p = found[idx];
                    if (p.Keys == null)
                        initialMode = ExtractorViewMode.Source;
                    else if (showLogo && p.Logo != null && _session.BatchSettings.SplitLogo)
                        initialMode = ExtractorViewMode.Logo;
                    else if (keepPageNumber != 0 && _session.ViewMode == ExtractorViewMode.Source)
                        initialMode = ExtractorViewMode.Source;
                    else if (sameFileReload && _session.ViewMode == ExtractorViewMode.Logo && p.Logo != null && _session.BatchSettings.SplitLogo)
                        initialMode = ExtractorViewMode.Logo;
                    else
                        initialMode = ExtractorViewMode.Keys;
                }

                _session.PutCachedPreview(filePath, found, idx, initialMode);
                SetViewModeSilent(initialMode);
                _session.IsLoadingDocument = false;
                _loadingOverlay.Hide();
                RenderCurrentPage(sameFileReload, hasLivePreview);
            }
            catch (OperationCanceledException)
            {
                if (ticket == _session.CurrentLoadTicket)
                {
                    CancelDelayedLoadingOverlay();
                    _session.IsLoadingDocument = false;
                    _loadingOverlay.Hide();
                }
            }
            catch (Exception ex)
            {
                if (ticket == _session.CurrentLoadTicket && !_detached)
                {
                    CancelDelayedLoadingOverlay();
                    _session.IsLoadingDocument = false;
                    _loadingOverlay.Hide();
                    _session.Plans = new List<Plan>();
                    _loadedFilePath = "";
                    _artboardCache.Clear();
                    RenderCurrentPage(false, false);
                    if (prompt != null) prompt.Text = "页面读取失败";
                    if (sub != null)
                    {
                        sub.Text = ex.Message;
                        sub.ToolTip = ex.Message;
                        sub.Visibility = Visibility.Visible;
                    }
                    if (!_session.IsBusy) item.Set("读取失败");
                }
            }
        }

        private void SetViewModeSilent(ExtractorViewMode mode)
        {
            _session.ViewMode = mode;
            _syncing = true;
            try
            {
                RadioButton src = Rad("Source");
                RadioButton keys = Rad("Keys");
                RadioButton logo = Rad("Logo");
                if (src != null) src.IsChecked = mode == ExtractorViewMode.Source;
                if (keys != null) keys.IsChecked = mode == ExtractorViewMode.Keys;
                if (logo != null) logo.IsChecked = mode == ExtractorViewMode.Logo;
            }
            finally
            {
                _syncing = false;
            }
        }

        private void ClearCrossfade()
        {
            _crossfadeSeq++;
            Image overlay = SceneCrossfadeImage;
            if (overlay == null) return;
            overlay.BeginAnimation(UIElement.OpacityProperty, null);
            overlay.Opacity = 0.0;
            overlay.Visibility = Visibility.Collapsed;
            overlay.Source = null;
        }

        private void SwapSceneSource(ImageSource nextSource, Thickness? nextMargin, bool animate)
        {
            Image scene = SceneImage;
            if (scene == null) return;

            ImageSource prevSource = scene.Source;
            Thickness prevMargin = scene.Margin;
            Thickness targetMargin = nextMargin.HasValue ? nextMargin.Value : prevMargin;

            bool shouldCrossfade = animate
                && !UiMotion.IsReducedMotion
                && prevSource != null
                && nextSource != null
                && !ReferenceEquals(prevSource, nextSource);

            if (shouldCrossfade)
            {
                Image overlay = SceneCrossfadeImage;
                if (overlay != null)
                {
                    int seq = ++_crossfadeSeq;
                    overlay.BeginAnimation(UIElement.OpacityProperty, null);
                    overlay.Source = prevSource;
                    overlay.Margin = prevMargin;

                    TransformGroup srcTg = scene.RenderTransform as TransformGroup;
                    TransformGroup dstTg = overlay.RenderTransform as TransformGroup;
                    if (srcTg != null && dstTg != null && srcTg.Children.Count >= 2 && dstTg.Children.Count >= 2)
                    {
                        ScaleTransform srcSc = srcTg.Children[0] as ScaleTransform;
                        TranslateTransform srcTt = srcTg.Children[1] as TranslateTransform;
                        ScaleTransform dstSc = dstTg.Children[0] as ScaleTransform;
                        TranslateTransform dstTt = dstTg.Children[1] as TranslateTransform;
                        if (srcSc != null && dstSc != null) { dstSc.ScaleX = srcSc.ScaleX; dstSc.ScaleY = srcSc.ScaleY; }
                        if (srcTt != null && dstTt != null) { dstTt.X = srcTt.X; dstTt.Y = srcTt.Y; }
                    }

                    overlay.Opacity = 1.0;
                    overlay.Visibility = Visibility.Visible;

                    if (scene.Margin != targetMargin)
                        scene.Margin = targetMargin;
                    scene.Source = nextSource;

                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    ease.Freeze();
                    DoubleAnimation fadeOut = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(95)));
                    fadeOut.EasingFunction = ease;
                    fadeOut.Completed += delegate
                    {
                        if (_crossfadeSeq == seq)
                        {
                            overlay.BeginAnimation(UIElement.OpacityProperty, null);
                            overlay.Opacity = 0.0;
                            overlay.Visibility = Visibility.Collapsed;
                            overlay.Source = null;
                        }
                    };
                    overlay.BeginAnimation(UIElement.OpacityProperty, fadeOut, HandoffBehavior.SnapshotAndReplace);
                    return;
                }
            }

            ClearCrossfade();
            if (scene.Margin != targetMargin)
                scene.Margin = targetMargin;
            scene.Source = nextSource;
        }

        private void RefreshScaleStatsOnly()
        {
            if (_session.Plans.Count == 0 || _session.ViewMode == ExtractorViewMode.Source)
                return;
            Plan p = _session.Plans[_session.PageIndex];
            if (p.Keys == null) return;

            bool isLogo = _session.ViewMode == ExtractorViewMode.Logo;
            bool split = _session.BatchSettings.SplitLogo;
            bool hasLogo = p.Logo != null;
            Rect r = isLogo ? p.LogoSize : p.Size;
            int k = _session.BatchSettings.Scale;
            _baseStatsText = Math.Ceiling(r.Width * k) + " × " + Math.Ceiling(r.Height * k) + " px  ·  " + k + "×  ·  "
                + (isLogo ? "PNG + SVG" : (!split ? "保留原图" : (hasLogo ? (p.Proof ? "含独立标样" : "已分离 Logo") : "未检测到 Logo")));

            TextBlock statsText = T("Stats");
            if (statsText != null && _session.ActiveTool == ExtractorTool.Pan)
            {
                int styleCode = ResolveEffectiveInkStyle(p, isLogo);
                statsText.ToolTip = _baseStatsText + "  ·  " + ExtractorSession.InkStyleName(styleCode) + (_session.InvertPreview ? "（预览反色中）" : "");
            }
        }

        internal void RenderCurrentPage()
        {
            RenderCurrentPage(false, false);
        }

        internal void RenderCurrentPage(bool preserveZoom, bool animateSwap)
        {
            if (_session.ActiveTool != ExtractorTool.Pan)
                CancelTool();
            else
                EndGesture();

            bool empty = _session.Plans.Count == 0;
            Item item = CurrentSelectedItem();
            TextBlock fileTitle = T("FileTitle");
            if (fileTitle != null)
            {
                fileTitle.Text = item == null ? "未选择文版" : item.FileName;
                fileTitle.ToolTip = item == null ? null : item.File;
            }

            Show("Empty", empty);
            Show("Browse", item == null && !_session.IsLoadingDocument);
            Show("Viewport", !empty);
            Show("ZoomBar", !empty);
            Show("CanvasToolRail", !empty);
            Show("Pager", _session.Plans.Count > 1);

            // Outer stage always stays calm CanvasBg (artboard paper/dark/checkerboard renders tightly inside SceneImage)
            // so switching styles or modes NEVER strobes the entire center canvas!
            Show("Pattern", false);
            Show("Checker", false);

            TextBlock statsText = T("Stats");
            if (statsText != null)
                statsText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

            if (!preserveZoom && _session.ZoomLevel != 1.0)
                Zoom(1.0);
            else if (!preserveZoom)
                ResetPanToOrigin();

            Enable("Source", !empty);

            if (empty)
            {
                Show("Theme", false);
                Enable("Keys", false);
                Enable("Logo", false);
                if (statsText != null) statsText.Text = "";
                TextBlock modeText = T("Mode");
                if (modeText != null) modeText.Text = "矢量预览";
                SwapSceneSource(null, null, false);

                if (!_session.IsLoadingDocument)
                {
                    TextBlock prompt = T("Prompt");
                    TextBlock sub = T("Sub");
                    if (prompt != null) prompt.Text = "拖入 PDF 文版";
                    if (sub != null) { sub.Text = ""; sub.Visibility = Visibility.Collapsed; }
                }
                UpdateActiveToolHint();
                return;
            }

            _session.PageIndex = Math.Max(0, Math.Min(_session.PageIndex, _session.Plans.Count - 1));
            Plan p = _session.Plans[_session.PageIndex];
            bool split = _session.BatchSettings.SplitLogo;
            bool hasLogo = p.Logo != null;

            Enable("Keys", p.Keys != null);
            Enable("Logo", hasLogo && split);

            if (p.Keys == null && _session.ViewMode != ExtractorViewMode.Source)
            {
                SetViewModeSilent(ExtractorViewMode.Source);
            }
            else if ((!hasLogo || !split) && _session.ViewMode == ExtractorViewMode.Logo)
            {
                SetViewModeSilent(p.Keys != null ? ExtractorViewMode.Keys : ExtractorViewMode.Source);
            }

            TextBlock pageName = T("PageName");
            if (pageName != null) pageName.Text = "第 " + p.Number + " 页";
            Enable("Prev", _session.PageIndex > 0);
            Enable("Next", _session.PageIndex + 1 < _session.Plans.Count);

            UpdateToolRailForView(p, item);

            if (_session.ViewMode == ExtractorViewMode.Source)
            {
                Show("Theme", false);
                TextBlock modeText = T("Mode");
                if (modeText != null)
                    modeText.Text = "PDF 原页 · " + (p.Keys == null ? "跳过" : "已识别");
                UpdateSourceStatsText();
                SwapSceneSource(p.Original, new Thickness(4, 4, 4, 4), animateSwap);
                UpdateActiveToolHint();
                return;
            }

            bool isLogo = _session.ViewMode == ExtractorViewMode.Logo;
            Show("Theme", true);
            TextBlock mText = T("Mode");
            if (mText != null)
                mText.Text = isLogo ? (p.Proof ? "独立 Logo 标样" : "独立 Logo") : p.Type;

            Rect r = isLogo ? p.LogoSize : p.Size;
            int k = _session.BatchSettings.Scale;
            _baseStatsText = Math.Ceiling(r.Width * k) + " × " + Math.Ceiling(r.Height * k) + " px  ·  " + k + "×  ·  "
                + (isLogo ? "PNG + SVG" : (!split ? "保留原图" : (hasLogo ? (p.Proof ? "含独立标样" : "已分离 Logo") : "未检测到 Logo")));

            if (statsText != null)
            {
                statsText.Text = "";
                statsText.ToolTip = _baseStatsText;
            }

            Thickness targetMargin = isLogo ? new Thickness(60, 28, 60, 28) : new Thickness(16, 6, 16, 6);
            RefreshStyle(animateSwap, targetMargin);
            UpdateActiveToolHint();
        }

        private void ResetPanToOrigin()
        {
            Image scene = SceneImage;
            if (scene == null) return;
            TransformGroup tg = scene.RenderTransform as TransformGroup;
            if (tg == null || tg.Children.Count < 2) return;
            TranslateTransform tt = tg.Children[1] as TranslateTransform;
            if (tt != null) { tt.X = 0.0; tt.Y = 0.0; }
        }

        private void UpdateSourceStatsText()
        {
            TextBlock statsText = T("Stats");
            if (statsText == null || _session.Plans.Count == 0) return;
            Plan p = _session.Plans[_session.PageIndex];
            statsText.SetResourceReference(TextBlock.ForegroundProperty, p.Keys == null ? "WarningBrush" : "TextMutedBrush");
            statsText.Text = p.Keys == null ? p.Type : "滚轮缩放后可框选键位或 Logo（仅对当前页生效）";
            statsText.ToolTip = statsText.Text;
        }

        /// <summary>
        /// Strictly filters the floating left vertical tool rail by current view (原页 / 键位图 / Logo).
        /// </summary>
        private void UpdateToolRailForView(Plan p, Item item)
        {
            bool busy = _session.IsBusy;
            ExtractorViewMode mode = _session.ViewMode;
            Selection edit = null;
            bool hasRegionEntry = item != null && p != null && item.Regions.TryGetValue(p.Number, out edit) && edit != null;
            bool hasOmit = hasRegionEntry && edit.Omit != null && edit.Omit.Length > 0;
            bool hasCustomKeys = hasRegionEntry && !edit.Keys.IsEmpty;
            bool hasCustomLogo = hasRegionEntry && !edit.Logo.IsEmpty;
            bool hasRegionHist = item != null && p != null && _session.HasRegionHistory(item.File, p.Number);

            Show("ToolPan", true);
            Enable("ToolPan", !busy);

            if (mode == ExtractorViewMode.Source)
            {
                Show("ToolSepEdit", false);
                Show("CropKeys", true);
                Show("CropLogo", true);
                Show("Exclude", false);
                Show("Lasso", false);
                Show("Pick", false);
                Show("ToolSepHistory", false);
                Show("Undo", true);
                Show("Reset", true);

                Enable("CropKeys", !busy);
                Enable("CropLogo", !busy && p != null && p.Keys != null && !p.Template);
                Enable("Undo", !busy && hasRegionHist);
                Enable("Reset", !busy && hasRegionEntry);

                SetToolTooltip("Undo", "撤销原页框选", "Ctrl+Z");
                SetToolTooltip("Reset", "恢复本页自动识别", null);
            }
            else if (mode == ExtractorViewMode.Keys)
            {
                Show("ToolSepEdit", false);
                Show("CropKeys", false);
                Show("CropLogo", false);
                Show("Exclude", true);
                Show("Lasso", true);
                Show("Pick", true);
                Show("ToolSepHistory", false);
                Show("Undo", true);
                Show("Reset", true);

                bool hasKeys = p != null && p.Keys != null;
                Enable("Exclude", !busy && hasKeys);
                Enable("Lasso", !busy && hasKeys);
                Enable("Pick", !busy && hasKeys);
                Enable("Undo", !busy && hasOmit);
                Enable("Reset", !busy && (hasOmit || hasCustomKeys || hasCustomLogo));

                SetToolTooltip("Undo", "撤销上一步删除", "Ctrl+Z");
                SetToolTooltip("Reset", "清除本页编辑记录", null);
            }
            else
            {
                // Logo view: only Pan + Undo/Reset for Logo selection
                Show("ToolSepEdit", false);
                Show("CropKeys", false);
                Show("CropLogo", false);
                Show("Exclude", false);
                Show("Lasso", false);
                Show("Pick", false);
                Show("ToolSepHistory", false);
                Show("Undo", true);
                Show("Reset", true);

                Enable("Undo", !busy && hasRegionHist);
                Enable("Reset", !busy && hasCustomLogo);

                SetToolTooltip("Undo", "撤销 Logo 框选", "Ctrl+Z");
                SetToolTooltip("Reset", "恢复自动识别 Logo", null);
            }

            UpdateToolButtonActiveStates();
            UpdateToolRailDensity();
        }

        private void SetToolTooltip(string btnName, string title, string shortcut)
        {
            Button btn = B(btnName);
            if (btn == null) return;
            btn.ToolTip = UiTheme.BuildShortcutTooltip(title, shortcut, null);
            AutomationProperties.SetName(btn, string.IsNullOrEmpty(shortcut) ? title : (title + " (" + shortcut + ")"));
        }

        private void UpdateToolButtonActiveStates()
        {
            ExtractorTool active = _session.ActiveTool;
            SetToolButtonActive("ToolPan", "IconGeoPointer", active == ExtractorTool.Pan);
            SetToolButtonActive("CropKeys", "IconGeoSelectKeys", active == ExtractorTool.CropKeys);
            SetToolButtonActive("CropLogo", "IconGeoSelectLogo", active == ExtractorTool.CropLogo);
            SetToolButtonActive("Exclude", "IconGeoRectDelete", active == ExtractorTool.RectDelete);
            SetToolButtonActive("Lasso", "IconGeoLassoDelete", active == ExtractorTool.LassoDelete);
            SetToolButtonActive("Pick", "IconGeoClickDelete", active == ExtractorTool.ClickDelete);
            _toolButtonsThemeDirty = false;
        }

        private void SetToolButtonActive(string btnName, string geoKey, bool isActive)
        {
            Button btn = B(btnName);
            if (btn == null) return;
            bool prevActive;
            bool hasPrev = _toolButtonActiveState.TryGetValue(btnName, out prevActive);
            btn.Tag = isActive ? "Active" : null;
            if (!_toolButtonsThemeDirty && hasPrev && prevActive == isActive && btn.Content != null)
                return;
            _toolButtonActiveState[btnName] = isActive;
            btn.Content = UiTheme.BuildStrokeIcon(geoKey, 16, isActive ? "IconPrimaryBrush" : "IconDefaultBrush");
        }

        private void UpdateActiveToolHint()
        {
            TextBlock label = T("ActiveToolLabel");
            TextBlock keyText = T("ActiveToolShortcut");
            if (label == null || keyText == null) return;

            if (_session.Plans.Count == 0 || _session.ActiveTool == ExtractorTool.Pan)
            {
                label.Text = "";
                keyText.Text = "";
                return;
            }

            switch (_session.ActiveTool)
            {
                case ExtractorTool.CropKeys:
                    label.Text = "框选键位";
                    keyText.Text = "Esc 退出";
                    break;
                case ExtractorTool.CropLogo:
                    label.Text = "框选 Logo";
                    keyText.Text = "Esc 退出";
                    break;
                case ExtractorTool.RectDelete:
                    label.Text = "框选删除";
                    keyText.Text = "Esc 退出";
                    break;
                case ExtractorTool.LassoDelete:
                    label.Text = "套索删除";
                    keyText.Text = "Esc 退出";
                    break;
                case ExtractorTool.ClickDelete:
                    label.Text = "点选删除";
                    keyText.Text = "Esc 退出";
                    break;
                default:
                    label.Text = "";
                    keyText.Text = "";
                    break;
            }
        }

        private int ResolveEffectiveInkStyle(Plan p, bool isLogo)
        {
            int fileStyleIdx = SelectedIdx("FileStyle");
            int logoStyleIdx = SelectedIdx("LogoStyle");
            int k = fileStyleIdx == 0 ? _session.BatchSettings.DefaultInkStyle : (fileStyleIdx - 1);

            if (isLogo)
                k = logoStyleIdx > 0 ? logoStyleIdx : ((k == 1 || k == 3) ? 3 : 2);
            else if (k == 0)
                k = p.Template ? 1 : 2;
            return k;
        }

        private DrawingImage GetOrBuildArtboardPreview(Plan p, bool isLogo, bool split, bool light, bool alpha)
        {
            string key = RuntimeHelpers.GetHashCode(p).ToString()
                + "|" + (isLogo ? "1" : "0")
                + "|" + (split ? "1" : "0")
                + "|" + (light ? "1" : "0")
                + "|" + (alpha ? "1" : "0")
                + "|" + (UiTheme.IsDark ? "D" : "L");

            DrawingImage cached;
            if (_artboardCache.TryGetValue(key, out cached) && cached != null)
                return cached;

            Rect r = isLogo ? p.LogoSize : p.Size;
            double w = r.Width > 0 ? r.Width : 1.0;
            double h = r.Height > 0 ? r.Height : 1.0;
            Rect bounds = new Rect(0, 0, w, h);

            DrawingImage rawArt = p.Draw(isLogo, split, light);
            var dg = new DrawingGroup();
            dg.ClipGeometry = new RectangleGeometry(bounds);

            using (DrawingContext dc = dg.Open())
            {
                if (alpha)
                {
                    // Crisp scaled checkerboard strictly inside artwork bounds (high-contrast for both light & dark keycaps in BOTH app themes!)
                    Color baseCol = light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(34, 34, 40); // plugin-lint: allow-canvas-color
                    Color cellCol = light ? Color.FromRgb(230, 233, 239) : Color.FromRgb(46, 46, 54); // plugin-lint: allow-canvas-color
                    SolidColorBrush baseBrush = new SolidColorBrush(baseCol);
                    SolidColorBrush cellBrush = new SolidColorBrush(cellCol);
                    baseBrush.Freeze();
                    cellBrush.Freeze();

                    double tile = Math.Max(4.0, Math.Max(w, h) / 42.0);
                    double half = tile * 0.5;
                    var cellGeo = new GeometryGroup();
                    cellGeo.Children.Add(new RectangleGeometry(new Rect(0, 0, half, half)));
                    cellGeo.Children.Add(new RectangleGeometry(new Rect(half, half, half, half)));
                    cellGeo.Freeze();

                    var checkerDrawing = new DrawingGroup();
                    checkerDrawing.Children.Add(new GeometryDrawing(baseBrush, null, new RectangleGeometry(new Rect(0, 0, tile, tile))));
                    checkerDrawing.Children.Add(new GeometryDrawing(cellBrush, null, cellGeo));
                    checkerDrawing.Freeze();

                    var checkerBrush = new DrawingBrush(checkerDrawing)
                    {
                        TileMode = TileMode.Tile,
                        Viewport = new Rect(0, 0, tile, tile),
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewbox = new Rect(0, 0, tile, tile),
                        ViewboxUnits = BrushMappingMode.Absolute
                    };
                    checkerBrush.Freeze();
                    dc.DrawRectangle(checkerBrush, null, bounds);
                }
                else
                {
                    Color bgCol = light
                        ? Color.FromRgb(255, 255, 255) // plugin-lint: allow-canvas-color
                        : Color.FromRgb(20, 20, 24);   // plugin-lint: allow-canvas-color
                    SolidColorBrush bgBrush = new SolidColorBrush(bgCol);
                    bgBrush.Freeze();
                    dc.DrawRectangle(bgBrush, null, bounds);
                }

                if (rawArt != null && rawArt.Drawing != null)
                {
                    dc.DrawDrawing(rawArt.Drawing);
                }

                // Subtle inset hairline rim strictly inside bounds so exact artboard edges read cleanly without shifting hit-test bounds
                Color rimCol = UiTheme.IsDark
                    ? Color.FromArgb(95, 92, 92, 104)  // plugin-lint: allow-canvas-color
                    : Color.FromArgb(95, 160, 166, 178); // plugin-lint: allow-canvas-color
                double penW = Math.Max(0.25, Math.Max(w, h) * 0.0014);
                double inset = penW * 0.5;
                if (w > penW * 2.0 && h > penW * 2.0)
                {
                    SolidColorBrush rimBrush = new SolidColorBrush(rimCol);
                    rimBrush.Freeze();
                    Pen rimPen = new Pen(rimBrush, penW);
                    rimPen.Freeze();
                    dc.DrawRectangle(null, rimPen, new Rect(inset, inset, w - penW, h - penW));
                }
            }

            dg.Freeze();
            DrawingImage result = new DrawingImage(dg);
            result.Freeze();
            _artboardCache[key] = result;
            return result;
        }

        internal void RefreshStyle()
        {
            RefreshStyle(false, null);
        }

        internal void RefreshStyle(bool animate)
        {
            RefreshStyle(animate, null);
        }

        private void RefreshStyle(bool animate, Thickness? targetMargin)
        {
            if (_session.Plans.Count == 0 || _session.ViewMode == ExtractorViewMode.Source)
                return;
            Plan p = _session.Plans[_session.PageIndex];
            if (p.Keys == null) return;

            bool isLogo = _session.ViewMode == ExtractorViewMode.Logo;
            int k = ResolveEffectiveInkStyle(p, isLogo);

            bool light = (k == 2 || k == 4) ^ _session.InvertPreview;
            bool alpha = k == 2 || k == 3;

            Show("Pattern", false);
            Show("Checker", false);

            DrawingImage preview = GetOrBuildArtboardPreview(p, isLogo, _session.BatchSettings.SplitLogo, light, alpha);
            SwapSceneSource(preview, targetMargin, animate);

            if (_session.ActiveTool != ExtractorTool.Pan)
                return;

            TextBlock statsText = T("Stats");
            if (statsText != null)
            {
                statsText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                statsText.Text = "";
                statsText.ToolTip = _baseStatsText + "  ·  " + ExtractorSession.InkStyleName(k) + (_session.InvertPreview ? "（预览反色中）" : "");
            }
        }

        // ==================== Zoom, Pan & Interactive Vector/Region Editing ====================

        public void FitCanvas()
        {
            Zoom(1.0);
        }

        internal void Move(double dx, double dy)
        {
            ClearCrossfade();
            Image scene = SceneImage;
            if (scene == null) return;
            TransformGroup tg = scene.RenderTransform as TransformGroup;
            if (tg == null || tg.Children.Count < 2) return;
            TranslateTransform tt = (TranslateTransform)tg.Children[1];
            double z = _session.ZoomLevel;
            double maxX = scene.ActualWidth * (z - 1.0) / 2.0;
            double maxY = scene.ActualHeight * (z - 1.0) / 2.0;
            tt.X = Math.Max(-maxX, Math.Min(maxX, tt.X + dx));
            tt.Y = Math.Max(-maxY, Math.Min(maxY, tt.Y + dy));
        }

        internal void Zoom(double value, Point? pos = null)
        {
            ClearCrossfade();
            Grid area = ViewportGrid;
            Image scene = SceneImage;
            if (area == null || scene == null) return;

            double before = _session.ZoomLevel;
            Show("Highlight", false);

            double next = Math.Min(18.0, Math.Max(1.0, value));
            _session.ZoomLevel = next;

            TransformGroup group = (TransformGroup)scene.RenderTransform;
            ScaleTransform sc = (ScaleTransform)group.Children[0];
            TranslateTransform tt = (TranslateTransform)group.Children[1];
            sc.ScaleX = sc.ScaleY = next;

            double x = pos.HasValue ? pos.Value.X - area.ActualWidth / 2.0 : 0.0;
            double y = pos.HasValue ? pos.Value.Y - area.ActualHeight / 2.0 : 0.0;
            Move((tt.X - x) * (next / before - 1.0), (tt.Y - y) * (next / before - 1.0));

            area.Cursor = _session.ActiveTool != ExtractorTool.Pan
                ? Cursors.Cross
                : (next > 1.0 ? Cursors.Hand : Cursors.Arrow);

            TextBlock zoomText = T("ZoomText");
            if (zoomText != null)
                zoomText.Text = Math.Round(next * 100.0) + "%";
        }

        internal void EndGesture()
        {
            _selecting = false;
            _panning = false;
            Show("SelectionBox", false);
            Show("LassoTrace", false);
            Show("Highlight", false);
            Grid area = ViewportGrid;
            if (area != null && area.IsMouseCaptured)
                area.ReleaseMouseCapture();
        }

        public void CancelTool()
        {
            _session.ActiveTool = ExtractorTool.Pan;
            EndGesture();
            Grid area = ViewportGrid;
            if (area != null)
                area.Cursor = _session.ZoomLevel > 1.0 ? Cursors.Hand : Cursors.Arrow;
            UpdateToolButtonActiveStates();
            UpdateActiveToolHint();
        }

        public void ChooseTool(ExtractorTool value)
        {
            ChooseTool((int)value);
        }

        internal void ChooseTool(int value)
        {
            if (_session.IsBusy || _session.Plans.Count == 0)
                return;

            ExtractorTool nextTool = (ExtractorTool)value;
            bool toggleOff = nextTool == _session.ActiveTool;
            CancelTool();

            if (toggleOff || nextTool == ExtractorTool.Pan)
            {
                if (_session.ViewMode == ExtractorViewMode.Source)
                    UpdateSourceStatsText();
                else
                    RefreshStyle();
                UpdateActiveToolHint();
                return;
            }

            _session.ActiveTool = nextTool;
            Grid area = ViewportGrid;
            if (area != null) area.Cursor = Cursors.Cross;
            UpdateToolButtonActiveStates();
            UpdateActiveToolHint();
            ShowToolHint("");
        }

        private void ShowToolHint(string prefix)
        {
            TextBlock statsText = T("Stats");
            if (statsText == null) return;
            string msg;
            switch (_session.ActiveTool)
            {
                case ExtractorTool.ClickDelete:
                    msg = "单击红色轮廓删除";
                    break;
                case ExtractorTool.LassoDelete:
                    msg = "按住左键圈选，松开闭合，按轮廓中心删除";
                    break;
                case ExtractorTool.RectDelete:
                    msg = "拖框删除中心在框内的轮廓";
                    break;
                case ExtractorTool.CropKeys:
                    msg = "框住完整键区，避开标注与外框";
                    break;
                case ExtractorTool.CropLogo:
                    msg = "圈住客户 Logo，避开尺寸线";
                    break;
                default:
                    return;
            }
            bool isDelete = (int)_session.ActiveTool >= (int)ExtractorTool.RectDelete;
            statsText.SetResourceReference(TextBlock.ForegroundProperty, string.IsNullOrEmpty(prefix) ? "TextMutedBrush" : "WarningBrush");
            statsText.Text = prefix + msg + (isDelete ? "  ·  Ctrl+Z 撤销" : "") + "  ·  Esc 退出";
            statsText.ToolTip = statsText.Text;
        }

        internal void ConfigureRegion(int type, Box box)
        {
            Item item = CurrentSelectedItem();
            if (item == null || _session.Plans.Count == 0 || _session.IsBusy)
                return;

            int pageNumber = _session.Plans[_session.PageIndex].Number;
            Selection existing;
            item.Regions.TryGetValue(pageNumber, out existing);
            _session.PushRegionHistory(item.File, pageNumber, existing);

            Selection r = existing ?? new Selection();
            if (type == 0)
            {
                item.Regions.Remove(pageNumber);
            }
            else
            {
                // A fresh recognition region changes the path sequence, so reset Omit on that page.
                item.Regions[pageNumber] = new Selection
                {
                    Keys = type == 1 ? box : r.Keys,
                    Logo = type == 2 ? box : r.Logo
                };
                if (type == 2)
                {
                    _session.BatchSettings.SplitLogo = true;
                    SyncControlsFromSettings();
                }
            }

            _session.InvalidateItemCache(item.File);
            LoadSelectedDocument(pageNumber, type == 2, true);
        }

        internal Point Local(Point p)
        {
            Rect size = _session.Plans[_session.PageIndex].Size;
            Point q = ViewportGrid.TranslatePoint(p, SceneImage);
            return new Point(q.X * size.Width / SceneImage.ActualWidth, q.Y * size.Height / SceneImage.ActualHeight);
        }

        internal int Hit(Point p)
        {
            Plan plan = _session.Plans[_session.PageIndex];
            Point q = Local(p);
            double tol = 1.6 * plan.Size.Width / (SceneImage.ActualWidth * _session.ZoomLevel);
            int near = -1;
            bool split = _session.BatchSettings.SplitLogo;
            if (plan.Template && !plan.Keys[0].FillContains(q))
                return -1;
            for (int i = plan.Hits.Count - 1; i >= 0; i--)
            {
                if (split && plan.Brands[i])
                    continue;
                Geometry g = plan.Hits[i];
                Rect r = g.Bounds;
                r.Inflate(tol, tol);
                if (!r.Contains(q))
                    continue;
                if (g.FillContains(q))
                    return i;
                if (near < 0 && g.StrokeContains(new Pen(Brushes.Black, tol * 2), q)) // plugin-lint: allow-canvas-color
                    near = i;
            }
            return near;
        }

        internal void Hover(Point p)
        {
            int i = Hit(p);
            Show("Highlight", i >= 0);
            if (i < 0) return;

            System.Windows.Shapes.Path h = Get<System.Windows.Shapes.Path>("Highlight");
            Plan plan = _session.Plans[_session.PageIndex];
            h.Data = plan.Hits[i];
            Point o = SceneImage.TranslatePoint(new Point(), ViewportGrid);
            h.RenderTransform = new MatrixTransform(
                SceneImage.ActualWidth * _session.ZoomLevel / plan.Size.Width,
                0,
                0,
                SceneImage.ActualHeight * _session.ZoomLevel / plan.Size.Height,
                o.X,
                o.Y);
        }

        internal void Begin(Point p)
        {
            if (_session.IsBusy || SceneImage == null || SceneImage.ActualWidth <= 0 || SceneImage.ActualHeight <= 0)
                return;
            _dragStart = p;
            ViewportGrid.CaptureMouse();
            _selecting = true;
            if (_session.ActiveTool == ExtractorTool.LassoDelete)
            {
                LassoPolygon.Points = new PointCollection { p };
                Show("LassoTrace", true);
            }
            else if (_session.ActiveTool != ExtractorTool.ClickDelete)
            {
                Show("SelectionBox", true);
                Drag(p);
            }
        }

        internal void Drag(Point p)
        {
            if (_session.ActiveTool == ExtractorTool.ClickDelete)
                return;
            if (_session.ActiveTool == ExtractorTool.LassoDelete)
            {
                PointCollection points = LassoPolygon.Points;
                if (points.Count == 0 || (points[points.Count - 1] - p).Length >= 1.5)
                    points.Add(p);
                return;
            }
            Rect r = new Rect(_dragStart, p);
            Border b = Get<Border>("SelectionBox");
            Canvas.SetLeft(b, r.Left);
            Canvas.SetTop(b, r.Top);
            b.Width = r.Width;
            b.Height = r.Height;
        }

        internal void Finish(Point p)
        {
            Drag(p);
            EndGesture();

            if (_session.ActiveTool == ExtractorTool.ClickDelete)
            {
                if ((_dragStart - p).Length > 4)
                    return;
                int at = Hit(p);
                if (at < 0)
                {
                    ShowToolHint("未点中  ·  ");
                    return;
                }
                DeleteShapes(new int[] { at });
                return;
            }

            if ((int)_session.ActiveTool < (int)ExtractorTool.RectDelete)
            {
                Rect r = new Rect(
                    ViewportGrid.TranslatePoint(_dragStart, SceneImage),
                    ViewportGrid.TranslatePoint(p, SceneImage));
                r.Intersect(new Rect(SceneImage.RenderSize));
                if (r.IsEmpty || r.Width < 1 || r.Height < 1)
                    return;
                int type = (int)_session.ActiveTool;
                CancelTool();
                ConfigureRegion(
                    type,
                    new Box(
                        (float)(r.X / SceneImage.ActualWidth),
                        (float)(r.Y / SceneImage.ActualHeight),
                        (float)(r.Width / SceneImage.ActualWidth),
                        (float)(r.Height / SceneImage.ActualHeight)));
                return;
            }

            Geometry selection;
            if (_session.ActiveTool == ExtractorTool.LassoDelete)
            {
                if (LassoPolygon.Points.Count < 3)
                {
                    ShowToolHint("请圈出范围  ·  ");
                    return;
                }
                StreamGeometry g = new StreamGeometry { FillRule = FillRule.EvenOdd };
                using (StreamGeometryContext c = g.Open())
                {
                    c.BeginFigure(Local(_dragStart), true, true);
                    c.PolyLineTo(LassoPolygon.Points.Skip(1).Select(Local).ToArray(), true, true);
                }
                selection = g;
            }
            else
            {
                selection = new RectangleGeometry(new Rect(Local(_dragStart), Local(p)));
            }

            Plan plan = _session.Plans[_session.PageIndex];
            bool split = _session.BatchSettings.SplitLogo;
            IEnumerable<int> ids = Enumerable.Range(0, plan.Hits.Count).Where(delegate(int i)
            {
                if (split && plan.Brands[i]) return false;
                Rect r = plan.Hits[i].Bounds;
                return selection.FillContains(new Point(r.X + r.Width / 2.0, r.Y + r.Height / 2.0));
            });
            DeleteShapes(ids);
        }

        private void DeleteShapes(IEnumerable<int> ids)
        {
            Plan plan = _session.Plans[_session.PageIndex];
            HashSet<int> chosen = new HashSet<int>(ids);
            if (chosen.Count == 0)
            {
                ShowToolHint("未圈中  ·  ");
                return;
            }
            if (plan.Template)
            {
                // Even-odd templates sometimes store the holes of a letter as separate paths.
                foreach (int i in chosen.ToArray())
                {
                    Geometry outer = plan.Hits[i];
                    for (int j = 0; j < plan.Hits.Count; j++)
                    {
                        if (!chosen.Contains(j) && outer.Bounds.Contains(plan.Hits[j].Bounds) && outer.FillContains(plan.Hits[j]))
                            chosen.Add(j);
                    }
                }
            }
            ApplyEdit(chosen.Select(i => plan.Cuts[i]).ToArray());
        }

        public void Undo()
        {
            if (_session.IsBusy || _session.Plans.Count == 0)
                return;

            Item item = CurrentSelectedItem();
            Plan current = _session.Plans[_session.PageIndex];
            if (item == null || current == null)
                return;

            if (_session.ViewMode == ExtractorViewMode.Keys)
            {
                if (current.Keys != null)
                    ApplyEdit(null);
                return;
            }

            // Source or Logo view: undo region crop / reset from isolated per-file-per-page history
            ExtractorRegionSnapshot snap;
            if (_session.TryPopRegionHistory(item.File, current.Number, out snap))
            {
                Selection restored = snap.ToSelection();
                if (restored == null)
                    item.Regions.Remove(current.Number);
                else
                    item.Regions[current.Number] = restored;

                _session.InvalidateItemCache(item.File);
                LoadSelectedDocument(current.Number, _session.ViewMode == ExtractorViewMode.Logo, true);
            }
        }

        public void ResetCurrentPage()
        {
            if (_session.IsBusy || _session.Plans.Count == 0)
                return;

            Item item = CurrentSelectedItem();
            Plan current = _session.Plans[_session.PageIndex];
            if (item == null || current == null)
                return;

            if (_session.ViewMode == ExtractorViewMode.Source)
            {
                ConfigureRegion(0, Box.Empty);
                return;
            }

            Selection r;
            if (!item.Regions.TryGetValue(current.Number, out r) || r == null)
                return;

            if (_session.ViewMode == ExtractorViewMode.Logo)
            {
                if (r.Logo.IsEmpty) return;
                _session.PushRegionHistory(item.File, current.Number, r);
                if (r.Keys.IsEmpty && (r.Omit == null || r.Omit.Length == 0))
                    item.Regions.Remove(current.Number);
                else
                    item.Regions[current.Number] = new Selection { Keys = r.Keys, Logo = Box.Empty, Omit = r.Omit };
                _session.InvalidateItemCache(item.File);
                LoadSelectedDocument(current.Number, true, true);
                return;
            }

            // Keys view: clear all vector delete steps on current page (fast restore via snapshot)
            if (r.Omit != null && r.Omit.Length > 0)
            {
                Plan next;
                try
                {
                    using (Art a = current.Restore())
                        next = Plan.Read(a, current.Number, new Cut[0][], current.Restore);
                }
                catch (Exception ex)
                {
                    TextBlock st = T("Stats");
                    if (st != null) st.Text = ex.Message;
                    return;
                }
                next.Original = current.Original;
                _session.Plans[_session.PageIndex] = next;
                if (r.Keys.IsEmpty && r.Logo.IsEmpty)
                    item.Regions.Remove(current.Number);
                else
                    item.Regions[current.Number] = new Selection { Keys = r.Keys, Logo = r.Logo, Omit = new Cut[0][] };

                int keyPages = _session.Plans.Count(x => x.Keys != null);
                item.Set("可导出 · " + keyPages + " 页");
                RenderCurrentPage();
                return;
            }

            // No Omit edits left, fall back to clearing manual region selection
            ConfigureRegion(0, Box.Empty);
        }

        private void ApplyEdit(Cut[] change)
        {
            Item item = CurrentSelectedItem();
            if (item == null || _session.IsBusy)
                return;

            Plan old = _session.Plans[_session.PageIndex];
            Selection r;
            if (!item.Regions.TryGetValue(old.Number, out r))
                r = new Selection();
            if (change == null && (r.Omit == null || r.Omit.Length == 0))
                return;

            Cut[][] steps = change == null
                ? r.Omit.Take(r.Omit.Length - 1).ToArray()
                : r.Omit.Concat(new Cut[][] { change }).ToArray();

            Plan next;
            try
            {
                using (Art a = old.Restore())
                    next = Plan.Read(a, old.Number, steps, old.Restore);
            }
            catch (Exception ex)
            {
                TextBlock statsText = T("Stats");
                if (statsText != null) statsText.Text = ex.Message;
                return;
            }

            Grid area = ViewportGrid;
            Point center = new Point(area.ActualWidth / 2.0, area.ActualHeight / 2.0);
            Point anchor = Local(center);
            double z = _session.ZoomLevel;
            int mode = (int)_session.ActiveTool;

            next.Original = old.Original;
            _session.Plans[_session.PageIndex] = next;
            item.Regions[old.Number] = new Selection { Keys = r.Keys, Logo = r.Logo, Omit = steps };
            item.Set(steps.Length > 0
                ? ("已修改 · " + _session.Plans.Count(x => x.Keys != null) + " 页")
                : ("可导出 · " + _session.Plans.Count(x => x.Keys != null) + " 页"));

            RenderCurrentPage();
            UpdateLayout();

            if (z > 1.0)
            {
                Zoom(z);
                Point target = SceneImage.TranslatePoint(
                    new Point(
                        (anchor.X + old.PageRect.X - next.PageRect.X) * SceneImage.ActualWidth / next.Size.Width,
                        (anchor.Y + old.PageRect.Y - next.PageRect.Y) * SceneImage.ActualHeight / next.Size.Height),
                    area);
                Move(center.X - target.X, center.Y - target.Y);
            }

            if (mode >= (int)ExtractorTool.RectDelete)
            {
                ChooseTool(mode);
                ShowToolHint(change == null ? "已撤销  ·  " : ("已删除 " + change.Length + " 条  ·  "));
            }
        }

        // ==================== Export Lifecycle Callbacks ====================

        private static readonly string[] ExportLockedControls = new string[]
        {
            "FileSettings", "Settings", "CanvasToolRail", "Clear", "Add", "QueueMoreBtn", "Folder",
            "SetRoot", "Queue", "Browse", "CompactScale", "SaveDefaultsBtn"
        };

        private async Task RunExportInteractiveAsync()
        {
            try
            {
                await _session.RunExportAsync(null, CancellationToken.None, false);
            }
            catch (Exception ex)
            {
                ShowAlert("无法启动导出", ex.Message, ToastLevel.Error);
            }
        }

        internal void OnExportStarted(int totalCount)
        {
            CancelTool();
            RefreshStyle();

            Show("FooterStatusHost", true);
            ProgressBar bar = Get<ProgressBar>("Progress");
            if (bar != null)
            {
                bar.Maximum = Math.Max(1, totalCount);
                bar.Value = 0;
                bar.Visibility = Visibility.Visible;
            }
            TextBlock st = T("Status");
            if (st != null) st.Text = "准备导出…";

            for (int i = 0; i < ExportLockedControls.Length; i++)
                Enable(ExportLockedControls[i], false);

            UpdateRunButtonVisual();
        }

        internal void OnExportProgress(int completed, int total, string message)
        {
            ProgressBar bar = Get<ProgressBar>("Progress");
            if (bar != null)
            {
                bar.Maximum = Math.Max(1, total);
                bar.Value = Math.Max(0, Math.Min(total, completed));
            }
            TextBlock st = T("Status");
            if (st != null && !string.IsNullOrEmpty(message))
                st.Text = message;
        }

        internal void OnExportStatusText(string shortText, string fullTooltip)
        {
            TextBlock st = T("Status");
            if (st != null)
            {
                st.Text = shortText ?? "";
                st.ToolTip = fullTooltip ?? shortText;
            }
            UpdateToolRailDensity();
        }

        internal void OnExportStopping()
        {
            UpdateRunButtonVisual();
        }

        internal void OnExportFinished(bool stopped, int errors, string statusText)
        {
            for (int i = 0; i < ExportLockedControls.Length; i++)
                Enable(ExportLockedControls[i], true);

            SyncFileSettings();
            Show("Progress", false);
            UpdateQueueUi();

            if (_session.Plans.Count > 0)
                UpdateToolRailForView(_session.Plans[_session.PageIndex], CurrentSelectedItem());
        }

        // ==================== File / Folder Pickers & Host Helpers ====================

        private Window ResolveOwnerWindow()
        {
            Window w = Window.GetWindow(this);
            if (w != null) return w;
            if (_session.Host != null && _session.Host.OwnerWindow != null)
                return _session.Host.OwnerWindow;
            return Application.Current != null ? Application.Current.MainWindow : null;
        }

        private void ShowAlert(string title, string message, ToastLevel level)
        {
            UiFeedback.Alert(ResolveOwnerWindow(), title, message, level, "知道了");
        }

        public void ChooseFiles()
        {
            if (_session.IsBusy) return;
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "PDF 文版|*.pdf",
                Multiselect = true,
                Title = "添加 PDF 文版"
            };
            Window owner = ResolveOwnerWindow();
            bool? ok = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            if (ok == true)
                AddFiles(dlg.FileNames);
        }

        private void SelectFolder(bool forOutput)
        {
            if (_session.IsBusy) return;
            using (WinForms.FolderBrowserDialog dlg = new WinForms.FolderBrowserDialog
            {
                Description = forOutput ? "选择当前文版提取任务的输出目录" : "选择包含 PDF 文版的文件夹",
                SelectedPath = forOutput ? (_session.OutputRoot ?? "") : ""
            })
            {
                if (dlg.ShowDialog() != WinForms.DialogResult.OK)
                    return;
                if (forOutput)
                {
                    _session.SetOutputRoot(dlg.SelectedPath);
                    UpdateQueueUi();
                }
                else
                {
                    AddFiles(new string[] { dlg.SelectedPath });
                }
            }
        }

        private void OpenOutputDirectory()
        {
            string target = !string.IsNullOrWhiteSpace(_session.LastOutputDir)
                ? _session.LastOutputDir
                : _session.OutputRoot;
            if (string.IsNullOrWhiteSpace(target))
                return;

            if (_session.Host != null)
            {
                try
                {
                    if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                    _session.Host.OpenPath(target);
                    return;
                }
                catch { }
            }

            try
            {
                if (!Directory.Exists(target)) Directory.CreateDirectory(target);
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ShowAlert("打开目录失败", ex.Message, ToastLevel.Error);
            }
        }

        private static FrameworkElement FindAncestorByName(DependencyObject start, string targetName, DependencyObject stopAt)
        {
            DependencyObject cur = start;
            while (cur != null && cur != stopAt)
            {
                FrameworkElement fe = cur as FrameworkElement;
                if (fe != null && string.Equals(fe.Name, targetName, StringComparison.Ordinal))
                    return fe;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return null;
        }

        internal void Detach()
        {
            if (_detached) return;
            _detached = true;
            CancelDelayedLoadingOverlay();
            ClearCrossfade();
            _artboardCache.Clear();
            EndGesture();
            UiTheme.ThemeChanged -= OnThemeChanged;
        }
    }
}
