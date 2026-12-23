using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Toolbox.AI;
using WinForms = System.Windows.Forms;

namespace Toolbox.Core
{
    /// <summary>
    /// 7.0 独立设置窗口（Ctrl+, 打开，可自由移动、调整大小）。
    /// - 左侧分类导航与顶部「搜索设置」常驻，右侧正文采用标题、说明与右对齐控件的简洁无框行布局；
    /// - 外观主题、减少动效等普通选项即时应用生效；输出路径、AI 连接、执行策略与插件默认值先校验后保存；
    /// - 仅在存在未保存更改时展示底部操作栏；校验失败聚焦对应字段且保持原值不被覆盖；
    /// - 版本号统一归置于「关于」页，插件默认值右上标注「仅用于新建任务」。
    /// </summary>
    public sealed class SettingsWindow : Window
    {
        public const string SectionAppearance = "appearance";
        public const string SectionFiles = "files";
        public const string SectionShortcuts = "shortcuts";
        public const string SectionAiConnection = "ai-connection";
        public const string SectionAiPolicy = "ai-policy";
        public const string SectionPlugins = "plugins";
        public const string SectionAbout = "about";

        private sealed class NavSectionDef
        {
            public string Group;
            public string Key;
            public string Label;
            public string IconGeoKey;
            public bool IsImportantConfig;
        }

        private sealed class SearchEntry
        {
            public string Title;
            public string CategoryPath;
            public string Description;
            public string Keywords;
            public string SectionKey;
            public string PluginKey;
            public string FieldKey;
        }

        private sealed class FieldBinding
        {
            public Control Control;
            public TextBlock ErrorLabel;
        }

        private static readonly NavSectionDef[] NavSections = new NavSectionDef[]
        {
            new NavSectionDef { Group = "通用", Key = SectionAppearance, Label = "外观", IconGeoKey = "IconGeoMonitor", IsImportantConfig = false },
            new NavSectionDef { Group = "通用", Key = SectionFiles, Label = "文件与输出", IconGeoKey = "IconGeoFolder", IsImportantConfig = true },
            new NavSectionDef { Group = "通用", Key = SectionShortcuts, Label = "快捷键", IconGeoKey = "IconGeoKeyboard", IsImportantConfig = false },
            new NavSectionDef { Group = "AI", Key = SectionAiConnection, Label = "AI 连接", IconGeoKey = "IconGeoAi", IsImportantConfig = true },
            new NavSectionDef { Group = "AI", Key = SectionAiPolicy, Label = "执行策略", IconGeoKey = "IconGeoCheck", IsImportantConfig = true },
            new NavSectionDef { Group = "扩展", Key = SectionPlugins, Label = "插件设置", IconGeoKey = "IconGeoPlugin", IsImportantConfig = true },
            new NavSectionDef { Group = "其他", Key = SectionAbout, Label = "关于", IconGeoKey = "IconGeoInfoCircle", IsImportantConfig = false }
        };

        private readonly SettingsStore _settings;
        private readonly PluginManager _pluginManager;
        private readonly FrameworkElement _root;

        // Chrome & layout elements
        private readonly Button _closeTitleBtn;
        private readonly TextBox _searchBox;
        private readonly TextBlock _searchPlaceholder;
        private readonly Button _clearSearchBtn;
        private readonly StackPanel _navHost;
        private readonly Border _bannerHost;
        private readonly InlineBanner _inlineBanner;
        private readonly ScrollViewer _contentScroll;
        private readonly Grid _headerMetaRow;
        private readonly Button _pluginBreadcrumbBtn;
        private readonly TextBlock _newTaskOnlyBadge;
        private readonly TextBlock _pageTitleText;
        private readonly Button _headerResetBtn;
        private readonly TextBlock _pageSubtitleText;
        private readonly StackPanel _pageBodyHost;
        private readonly Border _unsavedActionBar;
        private readonly Ellipse _footerStatusDot;
        private readonly TextBlock _footerStatusText;
        private readonly Button _discardBtn;
        private readonly Button _resetDefaultBtn;
        private readonly Button _saveBtn;
        private readonly Grid _toastOverlayHost;

        // Navigation & dirty draft state
        private string _currentSectionKey = SectionAppearance;
        private string _currentPluginKey = "";
        private bool _syncing;
        private bool _isApplyingLocalAppearance;
        private bool _suppressCloseConfirm;

        private ImportantSettingsDraft _importantDraft;
        private string _timeoutText;
        private string _maxRoundsText;
        private bool _importantDirty;
        private readonly HashSet<string> _dirtySections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Plugin drafts: pluginKey -> (settingKey -> raw value/string)
        private readonly Dictionary<string, Dictionary<string, object>> _pluginDrafts =
            new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _dirtyPlugins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Active page field controls for inline error highlighting
        private readonly Dictionary<string, FieldBinding> _activeFields =
            new Dictionary<string, FieldBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Button> _navButtons =
            new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Ellipse> _navDirtyDots =
            new Dictionary<string, Ellipse>(StringComparer.OrdinalIgnoreCase);

        // Live test connection controls
        private Button _testConnBtn;
        private TextBlock _testConnResultText;
        private CancellationTokenSource _testConnCts;

        private SettingsValidationResult _lastValidation = SettingsValidationResult.Valid();

        public event Action<SettingsStore> SettingsSaved;
        public event Action<string> AppearanceChanged;
        public event Action<ShellDockSide> LayoutDockSideChanged;
        public event Action<string> OutputRootChanged;

        public string CurrentSectionKey { get { return _currentSectionKey; } }
        public string CurrentPluginKey { get { return _currentPluginKey; } }
        public bool HasUnsavedChanges { get { return _importantDirty || _dirtyPlugins.Count > 0; } }
        public SettingsValidationResult LastValidationResult { get { return _lastValidation; } }

        public SettingsWindow(
            SettingsStore settings,
            PluginManager pluginManager = null,
            string initialSectionKey = null,
            string initialPluginKey = null)
        {
            _settings = settings ?? SettingsStore.Load();
            _pluginManager = pluginManager;

            UiTheme.EnsureLoaded();
            if (Application.Current == null)
            {
                Resources.MergedDictionaries.Add(UiTheme.LoadDictionary());
            }

            ConfigureWindowChrome();

            _root = LoadXamlRoot("SettingsWindow.xaml");
            Content = _root;

            _closeTitleBtn = Get<Button>("CloseTitleBtn");
            _searchBox = Get<TextBox>("SettingsSearchBox");
            _searchPlaceholder = Get<TextBlock>("SettingsSearchPlaceholder");
            _clearSearchBtn = Get<Button>("ClearSettingsSearchBtn");
            _navHost = Get<StackPanel>("NavHost");
            _bannerHost = Get<Border>("BannerHost");
            _contentScroll = Get<ScrollViewer>("ContentScroll");
            _headerMetaRow = Get<Grid>("HeaderMetaRow");
            _pluginBreadcrumbBtn = Get<Button>("PluginBreadcrumbBtn");
            _newTaskOnlyBadge = Get<TextBlock>("NewTaskOnlyBadge");
            _pageTitleText = Get<TextBlock>("PageTitleText");
            _headerResetBtn = Get<Button>("HeaderResetBtn");
            _pageSubtitleText = Get<TextBlock>("PageSubtitleText");
            _pageBodyHost = Get<StackPanel>("PageBodyHost");
            _unsavedActionBar = Get<Border>("UnsavedActionBar");
            _footerStatusDot = Get<Ellipse>("FooterStatusDot");
            _footerStatusText = Get<TextBlock>("FooterStatusText");
            _discardBtn = Get<Button>("DiscardBtn");
            _resetDefaultBtn = Get<Button>("ResetDefaultBtn");
            _saveBtn = Get<Button>("SaveBtn");
            _toastOverlayHost = Get<Grid>("ToastOverlayHost");

            _inlineBanner = UiFeedback.CreateBanner();
            if (_bannerHost != null)
                _bannerHost.Child = _inlineBanner;

            if (_toastOverlayHost != null)
            {
                UiFeedback.AttachToastHost(this, _toastOverlayHost);
                // ToastOverlayHost already lives in Grid.Row="1" (below 44px TitleBar), so Top=10 sits cleanly Top-Center
                UiFeedback.SetToastHostMargin(this, new Thickness(20, 10, 20, 16));
            }

            InitializeChromeIcons();
            ReloadImportantDraftFromStore();
            BuildNavigationRail();
            WireEvents();

            UiMotion.UserReducedMotion = _settings.ReduceMotion;
            UiTheme.ThemeChanged += OnGlobalThemeChanged;
            _settings.Changed += OnSettingsStoreChanged;

            string startSection = NormalizeSectionKey(initialSectionKey);
            if (!string.IsNullOrWhiteSpace(initialPluginKey))
            {
                startSection = SectionPlugins;
            }
            NavigateTo(startSection, initialPluginKey);
        }

        public T Get<T>(string name) where T : class
        {
            if (string.IsNullOrEmpty(name)) return null;
            T found = _root != null ? _root.FindName(name) as T : null;
            if (found != null) return found;
            // Support finding dynamic field controls by name (e.g. "AiBaseUrlBox")
            if (_pageBodyHost != null)
            {
                return FindVisualChildByName<T>(_pageBodyHost, name);
            }
            return null;
        }

        private static T FindVisualChildByName<T>(DependencyObject root, string name) where T : class
        {
            if (root == null) return null;
            FrameworkElement fe = root as FrameworkElement;
            if (fe != null && string.Equals(fe.Name, name, StringComparison.Ordinal))
            {
                T match = fe as T;
                if (match != null) return match;
            }
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                DependencyObject dep = child as DependencyObject;
                if (dep != null)
                {
                    T res = FindVisualChildByName<T>(dep, name);
                    if (res != null) return res;
                }
            }
            return null;
        }

        private void ConfigureWindowChrome()
        {
            Title = "设置 · " + ToolboxIdentity.DisplayTitle;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = UiTheme.ResolveUiFontFamily();
            FontSize = 13.5;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            Rect work = SystemParameters.WorkArea;
            Width = Math.Min(860, Math.Max(680, work.Width - 60));
            Height = Math.Min(620, Math.Max(480, work.Height - 60));
            MinWidth = 660;
            MinHeight = 460;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 44;
            chrome.ResizeBorderThickness = new Thickness(6);
            chrome.CornerRadius = new CornerRadius(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, chrome);

            SourceInitialized += delegate
            {
                ApplyNativeDwmChrome();
            };
            StateChanged += delegate
            {
                ApplyNativeDwmChrome();
            };
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint attrValue, int attrSize);

        private void ApplyNativeDwmChrome()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;

                bool isDark = UiTheme.IsDark;
                int darkVal = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int));

                bool isMaximized = (WindowState == WindowState.Maximized);
                int cornerPref = isMaximized ? 1 : 2; // DWMWCP_DONOTROUND : DWMWCP_ROUND
                int hrCorner = DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int));

                bool useNativeBorder = false;
                if (isMaximized)
                {
                    uint noBorder = 0xFFFFFFFE; // DWMWA_COLOR_NONE
                    DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(uint));
                }
                else
                {
                    Color rim = isDark ? Color.FromRgb(0x36, 0x36, 0x3C) : Color.FromRgb(0xDD, 0xE0, 0xE7);
                    SolidColorBrush rimBrush = TryFindResource("WindowRimBrush") as SolidColorBrush;
                    if (rimBrush != null) rim = rimBrush.Color;
                    uint colorRef = (uint)(rim.R | (rim.G << 8) | (rim.B << 16)); // Win32 COLORREF 0x00BBGGRR
                    int hrBorder = DwmSetWindowAttribute(hwnd, 34, ref colorRef, sizeof(uint));
                    useNativeBorder = (hrCorner == 0 && hrBorder == 0);
                }

                Border frame = Get<Border>("SettingsWindowFrame");
                if (frame != null)
                {
                    frame.BorderThickness = (isMaximized || useNativeBorder)
                        ? new Thickness(0)
                        : new Thickness(1);
                }
            }
            catch { }
        }

        private static FrameworkElement LoadXamlRoot(string resourceName)
        {
            Assembly asm = typeof(SettingsWindow).Assembly;
            Stream stream = asm.GetManifestResourceStream(resourceName);
            if (stream == null)
                throw new InvalidOperationException("Embedded resource '" + resourceName + "' was not found.");
            using (stream)
            {
                return (FrameworkElement)XamlReader.Load(stream);
            }
        }

        private void InitializeChromeIcons()
        {
            Border titleIcon = Get<Border>("TitleIconSlot");
            if (titleIcon != null)
                titleIcon.Child = UiTheme.BuildStrokeIcon("IconGeoSettings", 15, "IconDefaultBrush");

            Border backIcon = Get<Border>("BreadcrumbBackIconSlot");
            if (backIcon != null)
                backIcon.Child = UiTheme.BuildStrokeIcon("IconGeoChevronLeft", 13, "IconMutedBrush");

            if (_closeTitleBtn != null)
            {
                UiTheme.ConfigureIconButton(_closeTitleBtn, "IconGeoWinClose", 14, "关闭设置", "Esc", "IconDefaultBrush");
                WindowChrome.SetIsHitTestVisibleInChrome(_closeTitleBtn, true);
            }

            if (_clearSearchBtn != null)
                UiTheme.ConfigureIconButton(_clearSearchBtn, "IconGeoClose", 11, "清空搜索", null, "IconMutedBrush");
        }

        private void ReloadImportantDraftFromStore()
        {
            _importantDraft = _settings.CreateImportantDraft();
            _timeoutText = _importantDraft.AiTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            _maxRoundsText = _importantDraft.AiMaxToolRounds.ToString(CultureInfo.InvariantCulture);
            _importantDirty = false;
            _dirtySections.Clear();
        }

        private void WireEvents()
        {
            if (_closeTitleBtn != null)
                _closeTitleBtn.Click += delegate { Close(); };

            if (_saveBtn != null)
                _saveBtn.Click += delegate { TrySaveAll(); };

            if (_discardBtn != null)
                _discardBtn.Click += delegate { DiscardAllUnsavedChanges(); };

            if (_resetDefaultBtn != null)
                _resetDefaultBtn.Click += delegate { ResetCurrentPageToDefaults(); };

            if (_headerResetBtn != null)
                _headerResetBtn.Click += delegate { ResetCurrentPageToDefaults(); };

            if (_pluginBreadcrumbBtn != null)
            {
                _pluginBreadcrumbBtn.Click += delegate
                {
                    NavigateTo(SectionPlugins, null);
                };
            }

            if (_searchBox != null)
            {
                _searchBox.TextChanged += delegate { OnSearchQueryChanged(); };
                _searchBox.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.Key == Key.Escape && !string.IsNullOrEmpty(_searchBox.Text))
                    {
                        _searchBox.Text = "";
                        e.Handled = true;
                    }
                };
            }

            if (_clearSearchBtn != null)
            {
                _clearSearchBtn.Click += delegate
                {
                    if (_searchBox != null)
                    {
                        _searchBox.Text = "";
                        _searchBox.Focus();
                    }
                };
            }

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
                else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    if (HasUnsavedChanges)
                    {
                        TrySaveAll();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    if (_searchBox != null)
                    {
                        _searchBox.Focus();
                        _searchBox.SelectAll();
                        e.Handled = true;
                    }
                }
            };

            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
        }

        private void OnGlobalThemeChanged(bool isDark)
        {
            if (Dispatcher == null || Dispatcher.HasShutdownStarted)
                return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                ApplyNativeDwmChrome();
                if (_currentSectionKey == SectionAppearance && string.IsNullOrWhiteSpace(GetSearchQuery()))
                    RenderCurrentPage();
            }));
        }

        private void OnSettingsStoreChanged(SettingsStore store, string scope)
        {
            if (_isApplyingLocalAppearance || Dispatcher == null || Dispatcher.HasShutdownStarted)
                return;
            if (!string.Equals(scope, "layout", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(scope, "appearance", StringComparison.OrdinalIgnoreCase))
                return;

            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_isApplyingLocalAppearance)
                    return;
                if (_currentSectionKey == SectionAppearance && string.IsNullOrWhiteSpace(GetSearchQuery()))
                    RenderCurrentPage();
            }));
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!HasUnsavedChanges || _suppressCloseConfirm)
                return;

            bool discard = UiFeedback.Confirm(
                this,
                "未保存的更改",
                "当前有尚未保存的重要配置或插件默认值。关闭设置窗口将放弃未保存更改，原有配置不会被修改。",
                "放弃并关闭",
                "继续编辑",
                true);

            if (!discard)
            {
                e.Cancel = true;
                return;
            }
            _suppressCloseConfirm = true;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            UiTheme.ThemeChanged -= OnGlobalThemeChanged;
            if (_settings != null)
                _settings.Changed -= OnSettingsStoreChanged;
            CancelPendingConnectionTest();
        }

        private void CancelPendingConnectionTest()
        {
            try
            {
                if (_testConnCts != null)
                {
                    _testConnCts.Cancel();
                    _testConnCts.Dispose();
                    _testConnCts = null;
                }
            }
            catch
            {
            }
        }

        private string GetSearchQuery()
        {
            return _searchBox != null ? (_searchBox.Text ?? "").Trim() : "";
        }

        public void SetSearchQuery(string query)
        {
            if (_searchBox != null)
                _searchBox.Text = query ?? "";
            OnSearchQueryChanged();
        }

        private static string NormalizeSectionKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return SectionAppearance;
            string k = key.Trim().ToLowerInvariant();
            if (k == "general" || k == "theme" || k == "appearance") return SectionAppearance;
            if (k == "files" || k == "output" || k == "file") return SectionFiles;
            if (k == "shortcuts" || k == "hotkeys" || k == "keys") return SectionShortcuts;
            if (k == "ai" || k == "ai-connection" || k == "connection" || k == "provider") return SectionAiConnection;
            if (k == "ai-policy" || k == "policy" || k == "execution") return SectionAiPolicy;
            if (k == "plugins" || k == "plugin" || k == "extensions") return SectionPlugins;
            if (k == "about" || k == "version" || k == "info") return SectionAbout;
            return SectionAppearance;
        }

        // ==================== Left Grouped Navigation Rail ====================

        private void BuildNavigationRail()
        {
            if (_navHost == null)
                return;
            _navHost.Children.Clear();
            _navButtons.Clear();
            _navDirtyDots.Clear();

            string lastGroup = null;
            for (int i = 0; i < NavSections.Length; i++)
            {
                NavSectionDef def = NavSections[i];
                if (!string.Equals(lastGroup, def.Group, StringComparison.Ordinal))
                {
                    TextBlock grpLbl = new TextBlock
                    {
                        Text = def.Group,
                        FontSize = 11.5,
                        FontWeight = FontWeights.Medium,
                        Margin = new Thickness(10, lastGroup == null ? 8 : 16, 0, 5)
                    };
                    grpLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                    _navHost.Children.Add(grpLbl);
                    lastGroup = def.Group;
                }

                Button btn = new Button
                {
                    Height = 34,
                    Padding = new Thickness(10, 0, 10, 0),
                    Margin = new Thickness(0, 1, 0, 1),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Cursor = Cursors.Hand
                };
                btn.SetResourceReference(FrameworkElement.StyleProperty, "NavButton");
                AutomationProperties.SetName(btn, def.Group + " - " + def.Label);

                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement icon = UiTheme.BuildStrokeIcon(def.IconGeoKey, 16, "IconDefaultBrush");
                icon.Margin = new Thickness(0, 0, 10, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(icon, 0);
                row.Children.Add(icon);

                TextBlock text = new TextBlock
                {
                    Text = def.Label,
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                Grid.SetColumn(text, 1);
                row.Children.Add(text);

                Ellipse dirtyDot = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                dirtyDot.SetResourceReference(Shape.FillProperty, "WarningBrush");
                Grid.SetColumn(dirtyDot, 2);
                row.Children.Add(dirtyDot);

                btn.Content = row;
                string capturedKey = def.Key;
                btn.Click += delegate
                {
                    if (_searchBox != null && !string.IsNullOrEmpty(_searchBox.Text))
                        _searchBox.Text = "";
                    NavigateTo(capturedKey, null);
                };

                _navButtons[def.Key] = btn;
                _navDirtyDots[def.Key] = dirtyDot;
                _navHost.Children.Add(btn);
            }

            UpdateNavVisualStates();
        }

        private void UpdateNavVisualStates()
        {
            string query = GetSearchQuery();
            HashSet<string> matchedSections = null;
            if (!string.IsNullOrEmpty(query))
            {
                matchedSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<SearchEntry> hits = SearchAllSettings(query);
                for (int i = 0; i < hits.Count; i++)
                    matchedSections.Add(hits[i].SectionKey);
            }

            foreach (KeyValuePair<string, Button> kv in _navButtons)
            {
                bool active = string.IsNullOrEmpty(query) && string.Equals(kv.Key, _currentSectionKey, StringComparison.OrdinalIgnoreCase);
                kv.Value.Tag = active ? "Active" : null;
                kv.Value.ClearValue(Button.BackgroundProperty);
                kv.Value.ClearValue(Button.BorderBrushProperty);

                if (matchedSections != null)
                    kv.Value.Opacity = matchedSections.Contains(kv.Key) ? 1.0 : 0.42;
                else
                    kv.Value.Opacity = 1.0;

                Ellipse dot;
                if (_navDirtyDots.TryGetValue(kv.Key, out dot))
                {
                    bool dirty = kv.Key == SectionPlugins
                        ? _dirtyPlugins.Count > 0
                        : _dirtySections.Contains(kv.Key);
                    dot.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        // ==================== Navigation & Page Rendering ====================

        public void NavigateTo(string sectionKey, string pluginKey = null)
        {
            _currentSectionKey = NormalizeSectionKey(sectionKey);
            _currentPluginKey = (_currentSectionKey == SectionPlugins && !string.IsNullOrWhiteSpace(pluginKey))
                ? pluginKey.Trim()
                : "";

            HideBanner();
            UpdateNavVisualStates();
            RenderCurrentPage();
            UpdateFooterState();

            if (_contentScroll != null)
                _contentScroll.ScrollToTop();
        }

        private void OnSearchQueryChanged()
        {
            string q = GetSearchQuery();
            if (_searchPlaceholder != null)
                _searchPlaceholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (_clearSearchBtn != null)
                _clearSearchBtn.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Collapsed : Visibility.Visible;

            UpdateNavVisualStates();

            if (string.IsNullOrEmpty(q))
                RenderCurrentPage();
            else
                RenderSearchResultsPage(q);
        }

        private void RenderCurrentPage()
        {
            if (_pageBodyHost == null)
                return;

            _activeFields.Clear();
            _pageBodyHost.Children.Clear();
            _testConnBtn = null;
            _testConnResultText = null;

            bool isPluginSection = _currentSectionKey == SectionPlugins;
            bool inPluginSubpage = isPluginSection && !string.IsNullOrEmpty(_currentPluginKey);

            if (_headerMetaRow != null)
                _headerMetaRow.Visibility = isPluginSection ? Visibility.Visible : Visibility.Collapsed;
            if (_pluginBreadcrumbBtn != null)
                _pluginBreadcrumbBtn.Visibility = inPluginSubpage ? Visibility.Visible : Visibility.Collapsed;
            if (_newTaskOnlyBadge != null)
                _newTaskOnlyBadge.Visibility = isPluginSection ? Visibility.Visible : Visibility.Collapsed;

            bool hideReset = _currentSectionKey == SectionShortcuts || _currentSectionKey == SectionAbout;
            if (_resetDefaultBtn != null)
                _resetDefaultBtn.Visibility = hideReset ? Visibility.Collapsed : Visibility.Visible;
            if (_headerResetBtn != null)
                _headerResetBtn.Visibility = hideReset ? Visibility.Collapsed : Visibility.Visible;

            switch (_currentSectionKey)
            {
                case SectionAppearance:
                    RenderAppearancePage();
                    break;
                case SectionFiles:
                    RenderFilesPage();
                    break;
                case SectionShortcuts:
                    RenderShortcutsPage();
                    break;
                case SectionAiConnection:
                    RenderAiConnectionPage();
                    break;
                case SectionAiPolicy:
                    RenderAiPolicyPage();
                    break;
                case SectionPlugins:
                    if (inPluginSubpage)
                        RenderPluginSubpage(_currentPluginKey);
                    else
                        RenderPluginListPage();
                    break;
                case SectionAbout:
                    RenderAboutPage();
                    break;
            }
        }

        private void SetPageHeader(string title, string subtitle)
        {
            if (_pageTitleText != null)
                _pageTitleText.Text = title ?? "";
            if (_pageSubtitleText != null)
            {
                bool hasSub = !string.IsNullOrWhiteSpace(subtitle);
                _pageSubtitleText.Text = hasSub ? subtitle : "";
                _pageSubtitleText.Visibility = hasSub ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // -------------------- 1. 通用 · 外观（即时应用生效） --------------------

        private void RenderAppearancePage()
        {
            SetPageHeader("外观", "外观与辅助开关即时应用生效，无需点击保存。");

            StackPanel cardStack = new StackPanel();

            ComboBox themeCombo = new ComboBox { Width = 200, Height = 32 };
            themeCombo.Items.Add(new ComboBoxItem { Content = "深色", Tag = SettingsStore.ThemeDark });
            themeCombo.Items.Add(new ComboBoxItem { Content = "浅色", Tag = SettingsStore.ThemeLight });
            themeCombo.Items.Add(new ComboBoxItem { Content = "跟随系统", Tag = SettingsStore.ThemeSystem });
            SelectComboByTag(themeCombo, _settings.ThemeMode);
            themeCombo.SelectionChanged += delegate
            {
                if (_syncing) return;
                ComboBoxItem item = themeCombo.SelectedItem as ComboBoxItem;
                if (item == null || item.Tag == null) return;
                string mode = item.Tag.ToString();
                _settings.ApplyAppearanceOption(mode, null, true);
                bool dark = _settings.ResolveEffectiveDarkTheme();
                UiTheme.ApplyTheme(dark);
                RaiseAppearanceChanged("theme:" + mode);
                UiFeedback.ToastSuccess("已切换外观主题：" + item.Content.ToString(), this);
            };
            cardStack.Children.Add(BuildSettingRow("主题模式", "支持深色（默认）、浅色与跟随 Windows 系统设置实时联动", themeCombo, true, null));

            ComboBox dockSideCombo = new ComboBox
            {
                Name = "LayoutDockSideCombo",
                Width = 200,
                Height = 32
            };
            AutomationProperties.SetName(dockSideCombo, "界面布局方向");
            dockSideCombo.Items.Add(new ComboBoxItem { Content = "默认（右侧导航）", Tag = SettingsStore.DockSideRight });
            dockSideCombo.Items.Add(new ComboBoxItem { Content = "镜像（左侧导航）", Tag = SettingsStore.DockSideLeft });
            _syncing = true;
            try
            {
                SelectComboByTag(dockSideCombo, _settings.LayoutDockSide);
            }
            finally
            {
                _syncing = false;
            }
            dockSideCombo.SelectionChanged += delegate
            {
                if (_syncing) return;
                ComboBoxItem item = dockSideCombo.SelectedItem as ComboBoxItem;
                if (item == null || item.Tag == null) return;
                string sideStr = item.Tag.ToString();
                ShellDockSide side = ShellLayoutController.ParseDockSide(sideStr);
                _isApplyingLocalAppearance = true;
                try
                {
                    _settings.ApplyLayoutDockSide(sideStr, true);
                }
                finally
                {
                    _isApplyingLocalAppearance = false;
                }
                RaiseLayoutDockSideChanged(side);
                RaiseAppearanceChanged("layoutDockSide:" + sideStr);
                UiFeedback.ToastSuccess(side == ShellDockSide.Left ? "已切换为左侧镜像布局" : "已切换为右侧默认布局", this);
            };
            cardStack.Children.Add(BuildSettingRow("界面布局方向", "将工具、插件、帮助中心与设置导航栏及 AI 栏置于右侧（默认）或左侧（镜像），即时平滑切换", dockSideCombo, true, null));

            CheckBox reduceToggle = BuildToggleSwitch(_settings.ReduceMotion);
            AutomationProperties.SetName(reduceToggle, "减少动效");
            reduceToggle.Click += delegate
            {
                bool val = reduceToggle.IsChecked == true;
                _settings.ApplyAppearanceOption(null, val, true);
                UiMotion.UserReducedMotion = val;
                RaiseAppearanceChanged("reduceMotion");
                UiFeedback.ToastSuccess(val ? "已开启减少动效" : "已恢复标准过渡动效", this);
            };
            cardStack.Children.Add(BuildSettingRow("减少动效", "关闭窗口展开与面板过渡动画；同时自动尊重系统设置", reduceToggle, true, null));

            CheckBox sidebarToggle = BuildToggleSwitch(_settings.SidebarCollapsed);
            AutomationProperties.SetName(sidebarToggle, "工作区右栏默认仅显示图标");
            sidebarToggle.Click += delegate
            {
                _settings.SidebarCollapsed = sidebarToggle.IsChecked == true;
                try { _settings.Save(); } catch { }
                RaiseAppearanceChanged("sidebarCollapsed");
                UiFeedback.ToastSuccess("已更新右栏默认显示方式", this);
            };
            cardStack.Children.Add(BuildSettingRow("工作区右栏仅显示图标", "仅控制工具工作区内的侧栏文字偏好，不影响窄窗收展", sidebarToggle, true, null));

            CheckBox confirmCloseToggle = BuildToggleSwitch(_settings.ConfirmOnCloseBusy);
            AutomationProperties.SetName(confirmCloseToggle, "关闭运行中任务前确认");
            confirmCloseToggle.Click += delegate
            {
                _settings.ConfirmOnCloseBusy = confirmCloseToggle.IsChecked == true;
                try { _settings.Save(); } catch { }
                RaiseAppearanceChanged("confirmOnCloseBusy");
                UiFeedback.ToastSuccess("已更新防误关保护设置", this);
            };
            cardStack.Children.Add(BuildSettingRow("关闭运行中任务前确认", "防止导出或包装校验进行中误关闭标签或主窗口", confirmCloseToggle, false, null));

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 2, 0, 14)));

            if (!string.IsNullOrWhiteSpace(_settings.MigratedFromVersion) || !string.IsNullOrWhiteSpace(_settings.Backup50FilePath))
            {
                StackPanel migCard = new StackPanel();
                string detail = string.IsNullOrWhiteSpace(_settings.Backup50FilePath)
                    ? ("已从 " + _settings.MigratedFromVersion + " 配置平滑迁移。")
                    : ("已从 " + _settings.MigratedFromVersion + " 迁移，原始副本保留于：" + _settings.Backup50FilePath);
                TextBlock migTxt = new TextBlock
                {
                    Text = detail,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                };
                migTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                migCard.Children.Add(migTxt);
                _pageBodyHost.Children.Add(WrapInCard(migCard, new Thickness(0, 0, 0, 12)));
            }
        }

        // -------------------- 2. 通用 · 文件与输出（重要配置，校验后手动保存） --------------------

        private void RenderFilesPage()
        {
            SetPageHeader("文件与输出", "输出目录与防覆盖策略属于重要配置，修改后点击底部「保存」校验生效。");

            StackPanel cardStack = new StackPanel();

            // Default output root row
            Grid pathControl = new Grid { Width = 340 };
            pathControl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathControl.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pathControl.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBox outBox = new TextBox
            {
                Text = _importantDraft.DefaultOutputRoot ?? "",
                Height = 32,
                ToolTip = "留空则默认使用 桌面\\提效工具箱输出"
            };
            AutomationProperties.SetName(outBox, "默认输出根路径");
            Grid.SetColumn(outBox, 0);
            pathControl.Children.Add(outBox);

            Button browseBtn = new Button
            {
                Content = "浏览…",
                Height = 32,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(6, 0, 0, 0)
            };
            browseBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
            browseBtn.Click += delegate
            {
                string startDir = !string.IsNullOrWhiteSpace(outBox.Text) && Directory.Exists(outBox.Text.Trim())
                    ? outBox.Text.Trim()
                    : _settings.GetEffectiveOutputRoot();
                using (WinForms.FolderBrowserDialog dlg = new WinForms.FolderBrowserDialog
                {
                    Description = "选择默认输出根目录",
                    SelectedPath = startDir
                })
                {
                    if (dlg.ShowDialog() == WinForms.DialogResult.OK)
                    {
                        outBox.Text = dlg.SelectedPath;
                    }
                }
            };
            Grid.SetColumn(browseBtn, 1);
            pathControl.Children.Add(browseBtn);

            Button openBtn = new Button
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(6, 0, 0, 0)
            };
            openBtn.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
            UiTheme.ConfigureIconButton(openBtn, "IconGeoExternal", 14, "打开当前输出目录", null, "IconDefaultBrush");
            openBtn.Click += delegate
            {
                string dir = !string.IsNullOrWhiteSpace(outBox.Text) ? outBox.Text.Trim() : _settings.GetEffectiveOutputRoot();
                TryOpenDirectory(dir);
            };
            Grid.SetColumn(openBtn, 2);
            pathControl.Children.Add(openBtn);

            TextBlock outErr = CreateFieldErrorLabel();
            RegisterField("defaultOutputRoot", outBox, outErr);
            outBox.TextChanged += delegate
            {
                if (_syncing) return;
                _importantDraft.DefaultOutputRoot = outBox.Text ?? "";
                UiFeedback.ClearFieldState(outBox, outErr);
                MarkImportantDirty(SectionFiles);
            };

            string effectiveHint = "留空时默认输出至：" + _settings.GetEffectiveOutputRoot();
            cardStack.Children.Add(BuildSettingRow("默认输出根路径", effectiveHint, pathControl, true, outErr));

            // Conflict policy row
            ComboBox conflictCombo = new ComboBox { Width = 220, Height = 32 };
            conflictCombo.Items.Add(new ComboBoxItem { Content = "自动追加序号（防覆盖）", Tag = SettingsStore.ConflictAutoSuffix });
            conflictCombo.Items.Add(new ComboBoxItem { Content = "跳过已存在文件", Tag = SettingsStore.ConflictSkip });
            conflictCombo.Items.Add(new ComboBoxItem { Content = "直接覆盖已存在文件", Tag = SettingsStore.ConflictOverwrite });
            SelectComboByTag(conflictCombo, _importantDraft.ConflictPolicy);
            TextBlock conflictErr = CreateFieldErrorLabel();
            RegisterField("conflictPolicy", conflictCombo, conflictErr);
            conflictCombo.SelectionChanged += delegate
            {
                if (_syncing) return;
                ComboBoxItem sel = conflictCombo.SelectedItem as ComboBoxItem;
                if (sel == null || sel.Tag == null) return;
                _importantDraft.ConflictPolicy = sel.Tag.ToString();
                UiFeedback.ClearFieldState(conflictCombo, conflictErr);
                MarkImportantDirty(SectionFiles);
            };
            cardStack.Children.Add(BuildSettingRow(
                "冲突防覆盖策略",
                "多标签并发导出时自动避免同名目录或文件互相覆盖",
                conflictCombo,
                false,
                conflictErr));

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 6, 0, 14)));
        }

        // -------------------- 3. 通用 · 快捷键总览 --------------------

        private void RenderShortcutsPage()
        {
            SetPageHeader("快捷键", "全局导航、标签页与画布编辑常用快捷键总览。外部插件不可占用宿主保留快捷键。");

            _pageBodyHost.Children.Add(BuildGroupTitle("全局与窗口导航", false));
            _pageBodyHost.Children.Add(BuildShortcutsCard(new HelpKeyValueItem[]
            {
                new HelpKeyValueItem("F1", "窄窗内暂显帮助，工作区以独立标签页定位当前工具主题"),
                new HelpKeyValueItem("Ctrl + K", "打开命令、工具与设置快速搜索面板"),
                new HelpKeyValueItem("Ctrl + B", "窄窗内暂显工具名与搜索；工作区切换右栏图标/展开态"),
                new HelpKeyValueItem("Ctrl + 1 / 2 / 3 / 4 / 5", "返回 AI 窄窗 / 文版提取 / 流水码 / 包装校验 / 包装刀线"),
                new HelpKeyValueItem("Ctrl + T", "新建独立任务标签（或在右栏中键点击工具图标）"),
                new HelpKeyValueItem("Ctrl + W", "关闭当前活动任务标签（关闭最后一项自动回 AI 窄窗）"),
                new HelpKeyValueItem("Ctrl + ,", "打开独立设置窗口")
            }));

            _pageBodyHost.Children.Add(BuildGroupTitle("工具画布与设置窗口", true));
            _pageBodyHost.Children.Add(BuildShortcutsCard(new HelpKeyValueItem[]
            {
                new HelpKeyValueItem("H / K / L", "文版提取：平移视图 / 原页框选键位 / 原页框选 Logo"),
                new HelpKeyValueItem("Ctrl + Z", "撤销当前页上一步删除操作"),
                new HelpKeyValueItem("← / →", "包装校验：在画布焦点下逐处切换差异局部定位"),
                new HelpKeyValueItem("Esc", "关闭浮层、退出当前绘图工具、返回整页视图或关闭设置窗口"),
                new HelpKeyValueItem("Ctrl + S", "在独立设置窗口中校验并保存未保存更改")
            }));
        }

        private Border BuildShortcutsCard(HelpKeyValueItem[] items)
        {
            StackPanel stack = new StackPanel();
            for (int i = 0; i < items.Length; i++)
            {
                Border keyCap = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(10, 3, 10, 3),
                    VerticalAlignment = VerticalAlignment.Center
                };
                keyCap.SetResourceReference(Border.BackgroundProperty, "InputBg");
                TextBlock kt = new TextBlock
                {
                    Text = items[i].Key,
                    FontSize = 11.5,
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontWeight = FontWeights.Normal
                };
                kt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                keyCap.Child = kt;

                stack.Children.Add(BuildSettingRow(items[i].Value, null, keyCap, i < items.Length - 1, null));
            }
            return WrapInCard(stack, new Thickness(0, 2, 0, 14));
        }

        // -------------------- 4. AI · AI 连接（重要配置，DPAPI + 测试连接加载态） --------------------

        private void RenderAiConnectionPage()
        {
            SetPageHeader("AI 连接", "未填写 API Key 时自动使用零配置离线中文意图路由。连接参数修改后需点击「保存」通过校验生效。");

            StackPanel cardStack = new StackPanel();

            // Provider Preset
            ComboBox presetCombo = new ComboBox { Width = 220, Height = 32 };
            string[] presets = SettingsStore.GetPresetNames();
            for (int i = 0; i < presets.Length; i++)
                presetCombo.Items.Add(new ComboBoxItem { Content = presets[i], Tag = presets[i] });
            SelectComboByTag(presetCombo, _importantDraft.ProviderPreset);

            TextBox baseUrlBox = new TextBox
            {
                Name = "AiBaseUrlBox",
                Width = 320,
                Height = 32,
                Text = _importantDraft.BaseUrl ?? ""
            };
            AutomationProperties.SetName(baseUrlBox, "AI API Base URL");
            TextBlock baseUrlErr = CreateFieldErrorLabel();
            RegisterField("baseUrl", baseUrlBox, baseUrlErr);

            TextBox modelBox = new TextBox
            {
                Width = 260,
                Height = 32,
                Text = _importantDraft.Model ?? ""
            };
            AutomationProperties.SetName(modelBox, "AI 模型名称");
            TextBlock modelErr = CreateFieldErrorLabel();
            RegisterField("model", modelBox, modelErr);

            presetCombo.SelectionChanged += delegate
            {
                if (_syncing) return;
                ComboBoxItem sel = presetCombo.SelectedItem as ComboBoxItem;
                if (sel == null || sel.Tag == null) return;
                string presetName = sel.Tag.ToString();
                _importantDraft.ProviderPreset = presetName;
                string defUrl, defModel;
                if (!string.Equals(presetName, "Custom", StringComparison.OrdinalIgnoreCase)
                    && SettingsStore.TryGetPresetDefaults(presetName, out defUrl, out defModel))
                {
                    _syncing = true;
                    try
                    {
                        _importantDraft.BaseUrl = defUrl;
                        _importantDraft.Model = defModel;
                        baseUrlBox.Text = defUrl;
                        modelBox.Text = defModel;
                        UiFeedback.ClearFieldState(baseUrlBox, baseUrlErr);
                        UiFeedback.ClearFieldState(modelBox, modelErr);
                    }
                    finally { _syncing = false; }
                }
                MarkImportantDirty(SectionAiConnection);
            };

            baseUrlBox.TextChanged += delegate
            {
                if (_syncing) return;
                _importantDraft.BaseUrl = baseUrlBox.Text ?? "";
                UiFeedback.ClearFieldState(baseUrlBox, baseUrlErr);
                MarkImportantDirty(SectionAiConnection);
            };

            modelBox.TextChanged += delegate
            {
                if (_syncing) return;
                _importantDraft.Model = modelBox.Text ?? "";
                UiFeedback.ClearFieldState(modelBox, modelErr);
                MarkImportantDirty(SectionAiConnection);
            };

            cardStack.Children.Add(BuildSettingRow("服务商预设", "选择预设将自动填充推荐 Base URL 与模型名称", presetCombo, true, null));
            cardStack.Children.Add(BuildSettingRow("Base URL", "兼容 OpenAI Chat Completions 接口地址（http:// 或 https://）", baseUrlBox, true, baseUrlErr));
            cardStack.Children.Add(BuildSettingRow("模型名称", "例如 deepseek-chat / qwen-plus / gpt-4o-mini / gemini-2.0-flash", modelBox, true, modelErr));

            // API Key row (DPAPI encrypted, never overwrites stored key until Save!)
            StackPanel keyControlStack = new StackPanel { Width = 320 };
            Grid keyInputRow = new Grid();
            keyInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyInputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            PasswordBox apiKeyBox = new PasswordBox { Height = 32 };
            AutomationProperties.SetName(apiKeyBox, "API Key");
            if (_importantDraft.UpdateApiKey && !string.IsNullOrEmpty(_importantDraft.PlainApiKey))
                apiKeyBox.Password = _importantDraft.PlainApiKey;
            Grid.SetColumn(apiKeyBox, 0);
            keyInputRow.Children.Add(apiKeyBox);

            Button clearKeyBtn = new Button
            {
                Content = "清除",
                Height = 32,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(6, 0, 0, 0)
            };
            clearKeyBtn.SetResourceReference(FrameworkElement.StyleProperty, "DangerGhostButton");
            Grid.SetColumn(clearKeyBtn, 1);
            keyInputRow.Children.Add(clearKeyBtn);
            keyControlStack.Children.Add(keyInputRow);

            TextBlock keyStatusHint = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 5, 0, 0) };
            Action refreshKeyHint = delegate
            {
                if (_importantDraft.UpdateApiKey)
                {
                    if (!string.IsNullOrWhiteSpace(_importantDraft.PlainApiKey))
                    {
                        keyStatusHint.Text = "● 已输入新 Key（点击“保存”后通过 DPAPI 加密写入）";
                        keyStatusHint.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                    }
                    else
                    {
                        keyStatusHint.Text = "● 已标记清除 Key（点击“保存”后生效）";
                        keyStatusHint.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                    }
                }
                else if (_settings.HasApiKey())
                {
                    keyStatusHint.Text = "● 已安全保存（Windows DPAPI 本机加密）";
                    keyStatusHint.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
                }
                else
                {
                    keyStatusHint.Text = "未配置 Key（当前使用离线意图路由）";
                    keyStatusHint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                }
            };
            refreshKeyHint();
            keyControlStack.Children.Add(keyStatusHint);

            apiKeyBox.PasswordChanged += delegate
            {
                if (_syncing) return;
                _importantDraft.UpdateApiKey = true;
                _importantDraft.PlainApiKey = apiKeyBox.Password ?? "";
                refreshKeyHint();
                MarkImportantDirty(SectionAiConnection);
            };

            clearKeyBtn.Click += delegate
            {
                _syncing = true;
                try { apiKeyBox.Password = ""; }
                finally { _syncing = false; }
                _importantDraft.UpdateApiKey = true;
                _importantDraft.PlainApiKey = "";
                refreshKeyHint();
                MarkImportantDirty(SectionAiConnection);
            };

            cardStack.Children.Add(BuildSettingRow("API Key", "使用 Windows DPAPI 当前用户加密保存，本地 Ollama / LM Studio 可留空", keyControlStack, true, null));

            // Connection Test Row with Loading Spinner
            StackPanel testPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _testConnResultText = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                MaxWidth = 280,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            testPanel.Children.Add(_testConnResultText);

            _testConnBtn = new Button
            {
                Content = "测试连接",
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0)
            };
            _testConnBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
            AutomationProperties.SetName(_testConnBtn, "测试 AI 模型连接");
            _testConnBtn.Click += async delegate { await RunConnectionTestAsync(); };
            testPanel.Children.Add(_testConnBtn);

            cardStack.Children.Add(BuildSettingRow("连通性验证", "使用上方当前参数发送轻量探活请求，不会自动覆盖已保存配置", testPanel, false, null));

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 6, 0, 14)));
        }

        private async Task RunConnectionTestAsync()
        {
            if (_testConnBtn == null || _testConnResultText == null)
                return;

            string baseUrl = (_importantDraft.BaseUrl ?? "").Trim();
            string model = (_importantDraft.Model ?? "").Trim();
            string apiKey = _importantDraft.UpdateApiKey ? (_importantDraft.PlainApiKey ?? "") : _settings.GetApiKey();

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                _testConnResultText.Text = "× 请先填写有效的 Base URL";
                _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                UiFeedback.ToastWarning("请先填写 Base URL 再测试连接", this);
                return;
            }

            CancelPendingConnectionTest();
            _testConnCts = new CancellationTokenSource(TimeSpan.FromSeconds(18));
            CancellationToken token = _testConnCts.Token;

            UiFeedback.SetButtonLoading(_testConnBtn, true, "测试中…");
            _testConnResultText.Text = "正在连接服务商…";
            _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

            try
            {
                OpenAiClient client = new OpenAiClient(null, Math.Min(Math.Max(_settings.AiTimeoutSeconds, 10), 25), 1);
                AiConnectionTestResult res = await client.TestConnectionAsync(baseUrl, apiKey, model, token);
                if (res.Ok)
                {
                    _testConnResultText.Text = "✓ " + res.Message;
                    _testConnResultText.ToolTip = res.Message;
                    _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
                    UiFeedback.ToastSuccess("AI 连接测试成功（" + res.LatencyMs + " ms）", this);
                }
                else
                {
                    _testConnResultText.Text = "× " + res.Message;
                    _testConnResultText.ToolTip = res.Message;
                    _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                    UiFeedback.ToastError("AI 连接失败：" + res.Message, this);
                }
            }
            catch (Exception ex)
            {
                string msg = ex.GetBaseException().Message;
                _testConnResultText.Text = "× " + msg;
                _testConnResultText.ToolTip = msg;
                _testConnResultText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                UiFeedback.ToastError("测试连接异常：" + msg, this);
            }
            finally
            {
                UiFeedback.SetButtonLoading(_testConnBtn, false);
            }
        }

        // -------------------- 5. AI · 执行策略（重要配置，严格数值校验） --------------------

        private void RenderAiPolicyPage()
        {
            SetPageHeader("执行策略", "控制 AI 工具写入确认机制与调用超时上限，修改后点击「保存」校验生效。");

            StackPanel cardStack = new StackPanel();

            ComboBox modeCombo = new ComboBox { Width = 220, Height = 32 };
            modeCombo.Items.Add(new ComboBoxItem { Content = "写入前确认（推荐）", Tag = SettingsStore.ModeConfirmBeforeWrite });
            modeCombo.Items.Add(new ComboBoxItem { Content = "全自动执行", Tag = SettingsStore.ModeAuto });
            SelectComboByTag(modeCombo, _importantDraft.ExecutionMode);
            TextBlock modeErr = CreateFieldErrorLabel();
            RegisterField("executionMode", modeCombo, modeErr);
            modeCombo.SelectionChanged += delegate
            {
                if (_syncing) return;
                ComboBoxItem sel = modeCombo.SelectedItem as ComboBoxItem;
                if (sel == null || sel.Tag == null) return;
                _importantDraft.ExecutionMode = sel.Tag.ToString();
                UiFeedback.ClearFieldState(modeCombo, modeErr);
                MarkImportantDirty(SectionAiPolicy);
            };
            cardStack.Children.Add(BuildSettingRow(
                "工具写入策略",
                "写入或批量导出文件前展示参数确认卡片，避免误操作",
                modeCombo,
                true,
                modeErr));

            TextBox timeoutBox = new TextBox
            {
                Width = 140,
                Height = 32,
                Text = _timeoutText ?? SettingsStore.DefaultAiTimeoutSeconds.ToString(CultureInfo.InvariantCulture)
            };
            AutomationProperties.SetName(timeoutBox, "单次请求超时秒数");
            TextBlock timeoutErr = CreateFieldErrorLabel();
            RegisterField("aiTimeoutSeconds", timeoutBox, timeoutErr);
            timeoutBox.TextChanged += delegate
            {
                if (_syncing) return;
                _timeoutText = timeoutBox.Text ?? "";
                UiFeedback.ClearFieldState(timeoutBox, timeoutErr);
                MarkImportantDirty(SectionAiPolicy);
            };
            cardStack.Children.Add(BuildSettingRow(
                "单次请求超时（秒）",
                "有效范围 " + SettingsStore.MinAiTimeoutSeconds + " – " + SettingsStore.MaxAiTimeoutSeconds + " 秒（默认 " + SettingsStore.DefaultAiTimeoutSeconds + "）",
                BuildUnitInput(timeoutBox, "秒"),
                true,
                timeoutErr));

            TextBox roundsBox = new TextBox
            {
                Width = 140,
                Height = 32,
                Text = _maxRoundsText ?? SettingsStore.DefaultAiMaxToolRounds.ToString(CultureInfo.InvariantCulture)
            };
            AutomationProperties.SetName(roundsBox, "最大工具调用轮次");
            TextBlock roundsErr = CreateFieldErrorLabel();
            RegisterField("aiMaxToolRounds", roundsBox, roundsErr);
            roundsBox.TextChanged += delegate
            {
                if (_syncing) return;
                _maxRoundsText = roundsBox.Text ?? "";
                UiFeedback.ClearFieldState(roundsBox, roundsErr);
                MarkImportantDirty(SectionAiPolicy);
            };
            cardStack.Children.Add(BuildSettingRow(
                "最大工具调用轮次",
                "有效范围 " + SettingsStore.MinAiMaxToolRounds + " – " + SettingsStore.MaxAiMaxToolRounds + " 轮（默认 " + SettingsStore.DefaultAiMaxToolRounds + "）",
                BuildUnitInput(roundsBox, "轮"),
                true,
                roundsErr));

            CheckBox visionToggle = BuildToggleSwitch(_importantDraft.AiAllowWorkspaceVision);
            AutomationProperties.SetName(visionToggle, "允许 AI 读取当前工具界面状态与截图");
            visionToggle.Click += delegate
            {
                if (_syncing) return;
                _importantDraft.AiAllowWorkspaceVision = (visionToggle.IsChecked == true);
                MarkImportantDirty(SectionAiPolicy);
            };
            cardStack.Children.Add(BuildSettingRow(
                "允许 AI 读取当前工具界面状态与截图",
                "开启后 AI 可感知当前打开的盒型、尺寸、警告与画布画面并代为操作软件（纯文本模型自动降级）",
                visionToggle,
                false,
                null));

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 6, 0, 14)));
        }

        // -------------------- 6. 扩展 · 插件设置列表 + 子页（严格对齐草图 09） --------------------

        private sealed class PluginEntryInfo
        {
            public string Key;
            public string Name;
            public string IconGeoKey;
            public string Summary;
            public string Version;
            public bool IsExternal;
            public IList<PluginSettingSchema> Schemas;
        }

        private List<PluginEntryInfo> CollectPluginEntries()
        {
            List<PluginEntryInfo> list = new List<PluginEntryInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Always ensure built-in tools appear in canonical order
            AddOrMergePluginEntry(list, seen, "art", "文版提取", "IconGeoArt", "PDF 键位矢量提取、Logo 分离与批量导出", ToolboxIdentity.VersionString, false);
            AddOrMergePluginEntry(list, seen, "sn", "流水码", "IconGeoSerial", "批量条码生成、分箱排版与 CutContour 刀线", ToolboxIdentity.VersionString, false);
            AddOrMergePluginEntry(list, seen, "proof", "包装校验", "IconGeoProof", "新旧 PDF / AI 差异比对、自动对齐与 OCR", ToolboxIdentity.VersionString, false);
            AddOrMergePluginEntry(list, seen, "dieline", "包装刀线", "IconGeoDieline", "148 种包装盒型（含水口/锁槽/反压线、部位标注与实时参数高亮）、盒型库与 DXF/SVG/PDF 导出", ToolboxIdentity.VersionString, false);

            if (_pluginManager != null)
            {
                IList<IToolPlugin> loaded = _pluginManager.Plugins;
                for (int i = 0; i < loaded.Count; i++)
                {
                    PluginDescriptor d = loaded[i] != null ? loaded[i].Descriptor : null;
                    if (d == null || string.IsNullOrWhiteSpace(d.Key))
                        continue;
                    if (string.Equals(d.Key, "home", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (seen.Contains(d.Key))
                    {
                        for (int j = 0; j < list.Count; j++)
                        {
                            if (string.Equals(list[j].Key, d.Key, StringComparison.OrdinalIgnoreCase))
                            {
                                list[j].Schemas = GetPluginSchemas(d.Key);
                                break;
                            }
                        }
                        continue;
                    }

                    AddOrMergePluginEntry(
                        list,
                        seen,
                        d.Key,
                        string.IsNullOrWhiteSpace(d.Name) ? d.Key : d.Name,
                        string.IsNullOrWhiteSpace(d.IconGeoKey) ? "IconGeoExt" : d.IconGeoKey,
                        d.Summary ?? "",
                        string.IsNullOrWhiteSpace(d.Version) ? "1.0.0" : d.Version,
                        d.IsExternal);
                }
            }

            return list;
        }

        private void AddOrMergePluginEntry(
            List<PluginEntryInfo> list,
            HashSet<string> seen,
            string key,
            string name,
            string iconGeoKey,
            string summary,
            string version,
            bool isExternal)
        {
            if (seen.Contains(key))
                return;
            seen.Add(key);
            list.Add(new PluginEntryInfo
            {
                Key = key,
                Name = name,
                IconGeoKey = iconGeoKey,
                Summary = summary,
                Version = version,
                IsExternal = isExternal,
                Schemas = GetPluginSchemas(key)
            });
        }

        private IList<PluginSettingSchema> GetPluginSchemas(string pluginKey)
        {
            if (_pluginManager != null)
            {
                IList<PluginSettingSchema> s = _pluginManager.GetPluginSettingSchemas(pluginKey);
                if (s != null && s.Count > 0)
                    return s;
            }
            return SettingsStore.GetBuiltInPluginSettingSchemas(pluginKey);
        }

        private Dictionary<string, object> GetPluginFactoryDefaults(string pluginKey)
        {
            if (_pluginManager != null)
            {
                Dictionary<string, object> d = _pluginManager.GetPluginFactoryDefaults(pluginKey);
                if (d != null && d.Count > 0)
                    return d;
            }
            return SettingsStore.GetFactoryPluginDefaults(pluginKey);
        }

        private Dictionary<string, object> GetOrCreatePluginDraft(string pluginKey)
        {
            Dictionary<string, object> draft;
            if (!_pluginDrafts.TryGetValue(pluginKey, out draft))
            {
                draft = _settings.GetPluginDefaults(pluginKey);
                Dictionary<string, object> factory = GetPluginFactoryDefaults(pluginKey);
                foreach (KeyValuePair<string, object> kv in factory)
                {
                    if (!draft.ContainsKey(kv.Key))
                        draft[kv.Key] = OutputPathGuard.CloneValue(kv.Value);
                }
                _pluginDrafts[pluginKey] = draft;
            }
            return draft;
        }

        private void RenderPluginListPage()
        {
            SetPageHeader("插件设置", "配置各内置工具与扩展插件的新建任务默认值，已打开的任务实例不受影响。");

            List<PluginEntryInfo> entries = CollectPluginEntries();
            StackPanel cardStack = new StackPanel();

            for (int i = 0; i < entries.Count; i++)
            {
                PluginEntryInfo entry = entries[i];
                bool hasSubpage = entry.Schemas != null && entry.Schemas.Count > 0;
                bool isDirty = _dirtyPlugins.Contains(entry.Key);

                Border rowBorder = new Border
                {
                    BorderThickness = i < entries.Count - 1 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                    Padding = new Thickness(0, 2, 0, 2)
                };
                rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

                Button rowBtn = new Button
                {
                    Height = double.NaN,
                    Padding = new Thickness(8, 10, 8, 10),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    IsEnabled = hasSubpage,
                    Cursor = hasSubpage ? Cursors.Hand : Cursors.Arrow
                };
                rowBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButton");
                AutomationProperties.SetName(rowBtn, "配置插件默认值：" + entry.Name);

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement icon = UiTheme.BuildStrokeIcon(entry.IconGeoKey, 18, "IconDefaultBrush");
                icon.Margin = new Thickness(0, 0, 12, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(icon, 0);
                g.Children.Add(icon);

                StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                TextBlock nameTxt = new TextBlock
                {
                    Text = entry.Name,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold
                };
                nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                titleRow.Children.Add(nameTxt);

                Border badge = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badge.SetResourceReference(Border.BackgroundProperty, entry.IsExternal ? "SelectedBg" : "InputBg");
                TextBlock badgeTxt = new TextBlock
                {
                    Text = entry.IsExternal ? ("外部 DLL · v" + entry.Version) : "内置",
                    FontSize = 11
                };
                badgeTxt.SetResourceReference(TextBlock.ForegroundProperty, entry.IsExternal ? "TextPrimaryBrush" : "TextSecondaryBrush");
                badge.Child = badgeTxt;
                titleRow.Children.Add(badge);

                if (isDirty)
                {
                    TextBlock dirtyTxt = new TextBlock
                    {
                        Text = "· 未保存",
                        FontSize = 11.5,
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    dirtyTxt.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
                    titleRow.Children.Add(dirtyTxt);
                }

                textCol.Children.Add(titleRow);

                string summaryLine = BuildPluginSummaryLine(entry);
                TextBlock subTxt = new TextBlock
                {
                    Text = summaryLine,
                    FontSize = 12,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                subTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                textCol.Children.Add(subTxt);

                Grid.SetColumn(textCol, 1);
                g.Children.Add(textCol);

                if (hasSubpage)
                {
                    FrameworkElement chev = UiTheme.BuildStrokeIcon("IconGeoChevronRight", 14, "IconMutedBrush");
                    chev.Margin = new Thickness(12, 0, 2, 0);
                    chev.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(chev, 2);
                    g.Children.Add(chev);

                    string capturedKey = entry.Key;
                    rowBtn.Click += delegate { NavigateTo(SectionPlugins, capturedKey); };
                }
                else
                {
                    TextBlock noCfg = new TextBlock
                    {
                        Text = "无默认设置项",
                        FontSize = 11.5,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(12, 0, 2, 0)
                    };
                    noCfg.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                    Grid.SetColumn(noCfg, 2);
                    g.Children.Add(noCfg);
                }

                rowBtn.Content = g;
                rowBorder.Child = rowBtn;
                cardStack.Children.Add(rowBorder);
            }

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 6, 0, 16)));

            // External Plugins Directory & Load Report
            _pageBodyHost.Children.Add(BuildGroupTitle("外部热插拔目录与加载状态", false));
            StackPanel extStack = new StackPanel();
            string extDir = (_pluginManager != null && !string.IsNullOrWhiteSpace(_pluginManager.ExternalPluginDirectory))
                ? _pluginManager.ExternalPluginDirectory
                : System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");

            Button openExtBtn = new Button
            {
                Content = "打开 Plugins\\ 目录",
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0)
            };
            openExtBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonCompact");
            openExtBtn.Click += delegate { TryOpenDirectory(extDir); };
            extStack.Children.Add(BuildSettingRow("外部扩展目录", extDir, openExtBtn, _pluginManager != null && _pluginManager.LoadReports.Count > 0, null));

            if (_pluginManager != null && _pluginManager.LoadReports.Count > 0)
            {
                int failedCount = 0;
                int externalCount = 0;
                for (int i = 0; i < _pluginManager.LoadReports.Count; i++)
                {
                    PluginLoadReport rep = _pluginManager.LoadReports[i];
                    if (rep.IsExternal) externalCount++;
                    if (!rep.Loaded) failedCount++;
                }

                string reportSummary = string.Format(
                    CultureInfo.InvariantCulture,
                    "共记录 {0} 项（外部 DLL {1} 项，异常隔离 {2} 项）",
                    _pluginManager.LoadReports.Count,
                    externalCount,
                    failedCount);
                TextBlock repText = new TextBlock
                {
                    Text = reportSummary,
                    FontSize = 12,
                    Margin = new Thickness(0, 10, 0, 4)
                };
                repText.SetResourceReference(TextBlock.ForegroundProperty, failedCount > 0 ? "WarningBrush" : "TextSecondaryBrush");
                extStack.Children.Add(repText);

                for (int i = 0; i < _pluginManager.LoadReports.Count; i++)
                {
                    PluginLoadReport rep = _pluginManager.LoadReports[i];
                    if (!rep.IsExternal && rep.Loaded && string.IsNullOrWhiteSpace(rep.Warning))
                        continue;

                    string line = (string.IsNullOrWhiteSpace(rep.PluginName) ? rep.Source : rep.PluginName)
                        + " — "
                        + (rep.Loaded ? ("已加载" + (string.IsNullOrWhiteSpace(rep.Warning) ? "" : "（" + rep.Warning + "）")) : ("已隔离：" + rep.Error));
                    TextBlock itemTxt = new TextBlock
                    {
                        Text = "• " + line,
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 2)
                    };
                    itemTxt.SetResourceReference(TextBlock.ForegroundProperty, rep.Loaded ? "TextMutedBrush" : "DangerBrush");
                    extStack.Children.Add(itemTxt);
                }
            }

            _pageBodyHost.Children.Add(WrapInCard(extStack, new Thickness(0, 6, 0, 14)));
        }

        private string BuildPluginSummaryLine(PluginEntryInfo entry)
        {
            Dictionary<string, object> draft = GetOrCreatePluginDraft(entry.Key);
            if (string.Equals(entry.Key, "art", StringComparison.OrdinalIgnoreCase))
            {
                int sc = GetDictInt(draft, "scale", 20);
                int pg = GetDictInt(draft, "page", 0);
                bool split = GetDictBool(draft, "splitLogo", true);
                string pgLabel = pg == 0 ? "自动识别" : ("第 " + pg + " 页");
                return sc + "× · " + pgLabel + " · " + (split ? "单独导出 Logo" : "保留 Logo");
            }
            if (string.Equals(entry.Key, "sn", StringComparison.OrdinalIgnoreCase))
            {
                int count = GetDictInt(draft, "count", 100);
                int perBox = GetDictInt(draft, "perBox", 50);
                int cut = GetDictInt(draft, "cut", 2);
                string cutLabel = cut == 2 ? "整版刀线" : (cut == 1 ? "单码刀线" : "无刀线");
                return "默认 " + count + " 个 · 每箱 " + perBox + " 个 · " + cutLabel;
            }
            if (string.Equals(entry.Key, "proof", StringComparison.OrdinalIgnoreCase))
            {
                int mode = GetDictInt(draft, "mode", 0);
                bool align = GetDictBool(draft, "autoAlign", true);
                bool ocr = GetDictBool(draft, "useOcr", true);
                string mLabel = mode == 1 ? "精细校验" : (mode == 2 ? "原始像素" : "标准校验");
                return mLabel + " · " + (align ? "自动对齐" : "原位对比") + " · " + (ocr ? "OCR 开启" : "OCR 关闭");
            }
            if (string.Equals(entry.Key, "dieline", StringComparison.OrdinalIgnoreCase))
            {
                object matObj;
                string mat = TryGetDictValue(draft, "material", out matObj) && matObj != null ? Convert.ToString(matObj, CultureInfo.InvariantCulture) : "厚卡";
                object boardObj;
                double board = 0.5;
                if (TryGetDictValue(draft, "board", out boardObj))
                    OutputPathGuard.TryConvertDouble(boardObj, out board);
                int basis = GetDictInt(draft, "basis", 0);
                string basisLabel = basis == 1 ? "内尺寸" : (basis == 2 ? "外尺寸" : "压线中心");
                bool relief = GetDictBool(draft, "enableRelief", true);
                bool rev = GetDictBool(draft, "enableReverseCrease", false);
                List<string> fmts = new List<string>();
                if (GetDictBool(draft, "exportSvg", true)) fmts.Add("SVG");
                if (GetDictBool(draft, "exportDxf", true)) fmts.Add("DXF");
                if (GetDictBool(draft, "exportPdf", true)) fmts.Add("PDF");
                string fmtText = fmts.Count > 0 ? string.Join("/", fmts.ToArray()) : "仅核样";
                return mat + " " + board.ToString("0.##", CultureInfo.InvariantCulture) + " mm · " + basisLabel + " · " + (relief ? "水口开" : "水口关") + (rev ? " · 反压线" : "") + " · " + fmtText;
            }
            return string.IsNullOrWhiteSpace(entry.Summary) ? "点击配置新建任务默认参数" : entry.Summary;
        }

        private void RenderPluginSubpage(string pluginKey)
        {
            List<PluginEntryInfo> entries = CollectPluginEntries();
            PluginEntryInfo target = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Key, pluginKey, StringComparison.OrdinalIgnoreCase))
                {
                    target = entries[i];
                    break;
                }
            }

            if (target == null)
            {
                NavigateTo(SectionPlugins, null);
                return;
            }

            SetPageHeader(target.Name, null);

            IList<PluginSettingSchema> schemas = target.Schemas;
            if (schemas == null || schemas.Count == 0)
            {
                TextBlock none = new TextBlock
                {
                    Text = "该插件未声明可配置的默认值项。",
                    FontSize = 13,
                    Margin = new Thickness(0, 12, 0, 0)
                };
                none.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                _pageBodyHost.Children.Add(none);
                return;
            }

            Dictionary<string, object> draft = GetOrCreatePluginDraft(target.Key);

            // Group schemas preserving declaration order
            List<string> groupOrder = new List<string>();
            Dictionary<string, List<PluginSettingSchema>> grouped = new Dictionary<string, List<PluginSettingSchema>>(StringComparer.Ordinal);
            for (int i = 0; i < schemas.Count; i++)
            {
                PluginSettingSchema s = schemas[i];
                if (s == null || string.IsNullOrWhiteSpace(s.Key))
                    continue;
                string gName = string.IsNullOrWhiteSpace(s.Group) ? "基本参数" : s.Group.Trim();
                List<PluginSettingSchema> bucket;
                if (!grouped.TryGetValue(gName, out bucket))
                {
                    bucket = new List<PluginSettingSchema>();
                    grouped[gName] = bucket;
                    groupOrder.Add(gName);
                }
                bucket.Add(s);
            }

            for (int gIdx = 0; gIdx < groupOrder.Count; gIdx++)
            {
                string groupName = groupOrder[gIdx];
                List<PluginSettingSchema> items = grouped[groupName];

                // Exact match with sketch 09: omit redundant heading above first group ("基本参数"), show heading for subsequent groups ("输出选项" etc.)
                if (gIdx > 0)
                {
                    _pageBodyHost.Children.Add(BuildGroupTitle(groupName, true));
                }

                StackPanel cardStack = new StackPanel();
                for (int j = 0; j < items.Count; j++)
                {
                    PluginSettingSchema schema = items[j];
                    object curVal;
                    if (!TryGetDictValue(draft, schema.Key, out curVal))
                        curVal = schema.DefaultValue;

                    TextBlock errLabel = CreateFieldErrorLabel();
                    FrameworkElement ctrl = BuildSchemaControl(target.Key, schema, curVal, draft, errLabel);
                    string desc = schema.Description;
                    if (string.IsNullOrWhiteSpace(desc) && (schema.MinValue.HasValue || schema.MaxValue.HasValue))
                    {
                        desc = FormatRangeHint(schema);
                    }
                    cardStack.Children.Add(BuildSettingRow(schema.Label, desc, ctrl, j < items.Count - 1, errLabel));
                }

                _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, gIdx == 0 ? 12 : 6, 0, 12)));
            }
        }

        private FrameworkElement BuildSchemaControl(
            string pluginKey,
            PluginSettingSchema schema,
            object currentValue,
            Dictionary<string, object> draft,
            TextBlock errLabel)
        {
            string fieldMapKey = MakePluginFieldKey(pluginKey, schema.Key);

            if (schema.Kind == PluginSettingKind.Choice && schema.Options != null && schema.Options.Count > 0)
            {
                ComboBox combo = new ComboBox { Width = 200, Height = 32 };
                AutomationProperties.SetName(combo, schema.Label);
                int selIndex = 0;
                string curStr = Convert.ToString(currentValue, CultureInfo.InvariantCulture) ?? "";
                for (int i = 0; i < schema.Options.Count; i++)
                {
                    PluginSettingOption opt = schema.Options[i];
                    combo.Items.Add(new ComboBoxItem { Content = opt.Label, Tag = opt.Value });
                    string optStr = Convert.ToString(opt.Value, CultureInfo.InvariantCulture) ?? "";
                    if (string.Equals(curStr, optStr, StringComparison.OrdinalIgnoreCase))
                        selIndex = i;
                }
                combo.SelectedIndex = selIndex;
                RegisterField(fieldMapKey, combo, errLabel);
                combo.SelectionChanged += delegate
                {
                    if (_syncing) return;
                    ComboBoxItem sel = combo.SelectedItem as ComboBoxItem;
                    if (sel == null) return;
                    draft[schema.Key] = sel.Tag;
                    UiFeedback.ClearFieldState(combo, errLabel);
                    MarkPluginDirty(pluginKey);
                };
                return combo;
            }

            if (schema.Kind == PluginSettingKind.Toggle)
            {
                bool isOn;
                if (!OutputPathGuard.TryConvertBool(currentValue, out isOn))
                    OutputPathGuard.TryConvertBool(schema.DefaultValue, out isOn);

                CheckBox toggle = BuildToggleSwitch(isOn);
                AutomationProperties.SetName(toggle, schema.Label);
                RegisterField(fieldMapKey, toggle, errLabel);
                toggle.Click += delegate
                {
                    if (_syncing) return;
                    draft[schema.Key] = (toggle.IsChecked == true);
                    UiFeedback.ClearFieldState(toggle, errLabel);
                    MarkPluginDirty(pluginKey);
                };
                return toggle;
            }

            if (schema.Kind == PluginSettingKind.CheckBox)
            {
                bool isChecked;
                if (!OutputPathGuard.TryConvertBool(currentValue, out isChecked))
                    OutputPathGuard.TryConvertBool(schema.DefaultValue, out isChecked);

                CheckBox cb = new CheckBox
                {
                    Content = null,
                    IsChecked = isChecked,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(cb, schema.Label);
                RegisterField(fieldMapKey, cb, errLabel);
                cb.Click += delegate
                {
                    if (_syncing) return;
                    draft[schema.Key] = (cb.IsChecked == true);
                    UiFeedback.ClearFieldState(cb, errLabel);
                    MarkPluginDirty(pluginKey);
                };
                return cb;
            }

            // Integer / Decimal / Text
            TextBox tb = new TextBox
            {
                Width = (schema.Kind == PluginSettingKind.Text) ? 200 : 140,
                Height = 32,
                Text = currentValue == null ? "" : Convert.ToString(currentValue, CultureInfo.InvariantCulture)
            };
            AutomationProperties.SetName(tb, schema.Label);
            RegisterField(fieldMapKey, tb, errLabel);
            tb.TextChanged += delegate
            {
                if (_syncing) return;
                draft[schema.Key] = tb.Text ?? "";
                UiFeedback.ClearFieldState(tb, errLabel);
                MarkPluginDirty(pluginKey);
            };

            if (!string.IsNullOrWhiteSpace(schema.Unit))
                return BuildUnitInput(tb, schema.Unit);
            return tb;
        }

        // -------------------- 7. 其他 · 关于（版本与配置目录信息） --------------------

        private void RenderAboutPage()
        {
            SetPageHeader("关于", "应用版本、运行架构与配置目录信息。");

            StackPanel headerCard = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 14) };
            FrameworkElement mark = UiTheme.BuildProductBrandMark(36);
            mark.Margin = new Thickness(0, 0, 14, 0);
            headerCard.Children.Add(mark);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock appName = new TextBlock { Text = ToolboxIdentity.DisplayTitle, FontSize = 15, FontWeight = FontWeights.Medium };
            appName.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            meta.Children.Add(appName);

            TextBlock verText = new TextBlock { Text = "版本 " + ToolboxIdentity.VersionString + " · Windows x64 (.NET Framework 4.8)", FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
            verText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            meta.Children.Add(verText);
            headerCard.Children.Add(meta);
            _pageBodyHost.Children.Add(headerCard);

            StackPanel infoStack = new StackPanel();
            TextBlock cfgVal = new TextBlock { Text = SettingsStore.DefaultPath, FontSize = 12, MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = SettingsStore.DefaultPath };
            cfgVal.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            infoStack.Children.Add(BuildSettingRow("配置文件位置", "与旧版独立隔离，首次迁移时保留原始备份", cfgVal, true, null));

            TextBlock outVal = new TextBlock { Text = _settings.GetEffectiveOutputRoot(), FontSize = 12, MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = _settings.GetEffectiveOutputRoot() };
            outVal.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            infoStack.Children.Add(BuildSettingRow("当前输出目录", "各工具新建批次默认落盘位置", outVal, true, null));

            TextBlock offlineVal = new TextBlock { Text = "PDFium · ZXing · PP-OCRv4 (离线)", FontSize = 12 };
            offlineVal.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            infoStack.Children.Add(BuildSettingRow("本地引擎", "稿件只读、本地运算无需联网", offlineVal, false, null));

            _pageBodyHost.Children.Add(WrapInCard(infoStack, new Thickness(0, 2, 0, 14)));
        }

        // ==================== Live Search Filtering ====================

        private List<SearchEntry> BuildSearchIndex()
        {
            List<SearchEntry> list = new List<SearchEntry>();
            list.Add(new SearchEntry { Title = "主题模式（深色 / 浅色 / 跟随系统）", CategoryPath = "通用 / 外观", Description = "实时切换深浅主题或跟随 Windows 系统设置", Keywords = "主题 浅色 深色 暗黑 系统 配色 appearance light dark", SectionKey = SectionAppearance });
            list.Add(new SearchEntry { Title = "界面布局方向（右侧默认 / 左侧镜像）", CategoryPath = "通用 / 外观", Description = "将工具、插件、帮助中心、设置导航栏与 AI 栏切换至右侧或左侧镜像布局", Keywords = "镜像 布局 左侧 右侧 侧栏 导航 切换 方向 mirror left right dock layout", SectionKey = SectionAppearance });
            list.Add(new SearchEntry { Title = "减少动效", CategoryPath = "通用 / 外观", Description = "关闭非必要界面过渡与窗口收展动画", Keywords = "动效 动画 减少 流畅 motion", SectionKey = SectionAppearance });
            list.Add(new SearchEntry { Title = "工作区右栏仅显示图标", CategoryPath = "通用 / 外观", Description = "控制工具工作区右侧导航栏展开偏好", Keywords = "侧栏 右栏 导航 折叠 sidebar", SectionKey = SectionAppearance });
            list.Add(new SearchEntry { Title = "关闭运行中任务前确认", CategoryPath = "通用 / 外观", Description = "任务进行中防误关提示", Keywords = "确认 关闭 忙碌 保护", SectionKey = SectionAppearance });
            list.Add(new SearchEntry { Title = "默认输出根路径", CategoryPath = "通用 / 文件与输出", Description = "统一配置各工具默认输出文件夹", Keywords = "输出 路径 目录 文件夹 output path", SectionKey = SectionFiles, FieldKey = "defaultOutputRoot" });
            list.Add(new SearchEntry { Title = "冲突防覆盖策略", CategoryPath = "通用 / 文件与输出", Description = "自动追加序号、跳过或覆盖同名文件", Keywords = "冲突 覆盖 防覆盖 批次 conflict", SectionKey = SectionFiles, FieldKey = "conflictPolicy" });
            list.Add(new SearchEntry { Title = "快捷键总览", CategoryPath = "通用 / 快捷键", Description = "查看全局 F1 / Ctrl+K / Ctrl+B / 标签与画布快捷键", Keywords = "快捷键 热键 f1 ctrl shortcut", SectionKey = SectionShortcuts });
            list.Add(new SearchEntry { Title = "AI 服务商预设与 Base URL", CategoryPath = "AI / AI 连接", Description = "DeepSeek / Qwen / OpenAI / Gemini / Ollama / LM Studio", Keywords = "ai 模型 base url deepseek qwen openai gemini ollama lm studio", SectionKey = SectionAiConnection, FieldKey = "baseUrl" });
            list.Add(new SearchEntry { Title = "API Key（DPAPI 加密）与测试连接", CategoryPath = "AI / AI 连接", Description = "本机加密保存 API Key 并验证连通性", Keywords = "api key 密钥 dpapi 加密 测试连接", SectionKey = SectionAiConnection });
            list.Add(new SearchEntry { Title = "工具写入策略（写入前确认 / 全自动）", CategoryPath = "AI / 执行策略", Description = "控制 AI 写入文件前的确认卡片", Keywords = "执行策略 确认 自动 模式 confirm auto", SectionKey = SectionAiPolicy, FieldKey = "executionMode" });
            list.Add(new SearchEntry { Title = "单次请求超时与最大工具轮次", CategoryPath = "AI / 执行策略", Description = "配置 AI 超时时间（5–600秒）与最大轮次（1–32，默认 16 轮，支持流式输出与实时步骤）", Keywords = "超时 轮次 流式 步骤 历史对话 加宽 timeout rounds stream", SectionKey = SectionAiPolicy, FieldKey = "aiTimeoutSeconds" });
            list.Add(new SearchEntry { Title = "允许 AI 读取当前工具界面状态与截图", CategoryPath = "AI / 执行策略", Description = "控制 AI 界面视觉感知与代操作软件权限（支持持久化历史对话与面板加宽）", Keywords = "界面感知 视觉 截图 ai vision screenshot 看界面 历史对话 加宽", SectionKey = SectionAiPolicy });
            list.Add(new SearchEntry { Title = "关于与版本信息", CategoryPath = "其他 / 关于", Description = ToolboxIdentity.DisplayTitle + " · 版本与配置文件目录", Keywords = "关于 版本 version about 1.1 1.1.0", SectionKey = SectionAbout });

            List<PluginEntryInfo> plugins = CollectPluginEntries();
            for (int i = 0; i < plugins.Count; i++)
            {
                PluginEntryInfo p = plugins[i];
                list.Add(new SearchEntry
                {
                    Title = p.Name + " 默认设置",
                    CategoryPath = "扩展 / 插件设置",
                    Description = p.Summary,
                    Keywords = p.Key + " " + p.Name + " 插件 默认 新建任务",
                    SectionKey = SectionPlugins,
                    PluginKey = p.Key
                });

                if (p.Schemas != null)
                {
                    for (int j = 0; j < p.Schemas.Count; j++)
                    {
                        PluginSettingSchema s = p.Schemas[j];
                        if (s == null) continue;
                        list.Add(new SearchEntry
                        {
                            Title = p.Name + " · " + s.Label,
                            CategoryPath = "扩展 / 插件设置 / " + p.Name,
                            Description = string.IsNullOrWhiteSpace(s.Description) ? "仅用于新建任务" : s.Description,
                            Keywords = p.Name + " " + p.Key + " " + s.Key + " " + s.Label + " " + s.Group,
                            SectionKey = SectionPlugins,
                            PluginKey = p.Key,
                            FieldKey = MakePluginFieldKey(p.Key, s.Key)
                        });
                    }
                }
            }
            return list;
        }

        private List<SearchEntry> SearchAllSettings(string query)
        {
            List<SearchEntry> all = BuildSearchIndex();
            List<SearchEntry> hits = new List<SearchEntry>();
            string[] terms = (query ?? "").Trim().Split(new char[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0)
                return all;

            for (int i = 0; i < all.Count; i++)
            {
                SearchEntry item = all[i];
                string hay = (item.Title + " " + item.CategoryPath + " " + item.Description + " " + item.Keywords);
                bool matched = true;
                for (int k = 0; k < terms.Length; k++)
                {
                    if (hay.IndexOf(terms[k], StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched)
                    hits.Add(item);
            }
            return hits;
        }

        private void RenderSearchResultsPage(string query)
        {
            if (_pageBodyHost == null)
                return;

            _activeFields.Clear();
            _pageBodyHost.Children.Clear();
            if (_headerMetaRow != null) _headerMetaRow.Visibility = Visibility.Collapsed;

            List<SearchEntry> hits = SearchAllSettings(query);
            SetPageHeader("搜索设置", "关键词 “" + query + "” 共找到 " + hits.Count + " 项匹配设置");

            if (hits.Count == 0)
            {
                StackPanel emptyCard = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 18) };
                TextBlock emptyTxt = new TextBlock
                {
                    Text = "未找到匹配的设置项，请尝试搜索“主题”“输出”“API”“倍率”“每箱”“OCR”或“刀线”。",
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center
                };
                emptyTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                emptyCard.Children.Add(emptyTxt);
                _pageBodyHost.Children.Add(WrapInCard(emptyCard, new Thickness(0, 8, 0, 0)));
                return;
            }

            StackPanel cardStack = new StackPanel();
            for (int i = 0; i < hits.Count; i++)
            {
                SearchEntry hit = hits[i];
                Border rowBorder = new Border
                {
                    BorderThickness = i < hits.Count - 1 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                    Padding = new Thickness(0, 2, 0, 2)
                };
                rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

                Button btn = new Button
                {
                    Height = double.NaN,
                    Padding = new Thickness(8, 9, 8, 9),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Cursor = Cursors.Hand
                };
                btn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButton");

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel sp = new StackPanel();
                TextBlock title = new TextBlock
                {
                    Text = hit.Title,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold
                };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                sp.Children.Add(title);

                TextBlock sub = new TextBlock
                {
                    Text = hit.CategoryPath + (string.IsNullOrWhiteSpace(hit.Description) ? "" : "  ·  " + hit.Description),
                    FontSize = 12,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                sp.Children.Add(sub);

                Grid.SetColumn(sp, 0);
                g.Children.Add(sp);

                FrameworkElement chev = UiTheme.BuildStrokeIcon("IconGeoChevronRight", 13, "IconMutedBrush");
                chev.VerticalAlignment = VerticalAlignment.Center;
                chev.Margin = new Thickness(10, 0, 0, 0);
                Grid.SetColumn(chev, 1);
                g.Children.Add(chev);

                btn.Content = g;
                SearchEntry captured = hit;
                btn.Click += delegate
                {
                    if (_searchBox != null) _searchBox.Text = "";
                    NavigateTo(captured.SectionKey, captured.PluginKey);
                    if (!string.IsNullOrWhiteSpace(captured.FieldKey))
                    {
                        FieldBinding fb;
                        if (_activeFields.TryGetValue(captured.FieldKey, out fb) && fb.Control != null)
                        {
                            fb.Control.Focus();
                            UiMotion.PulseHighlight(fb.Control, 220);
                        }
                    }
                };

                rowBorder.Child = btn;
                cardStack.Children.Add(rowBorder);
            }

            _pageBodyHost.Children.Add(WrapInCard(cardStack, new Thickness(0, 6, 0, 14)));
        }

        // ==================== Strict Validation & Atomic Save ====================

        public void ApplyPluginDefaultsDraft(string pluginKey, Dictionary<string, object> draftValues)
        {
            if (string.IsNullOrWhiteSpace(pluginKey) || draftValues == null)
                return;
            Dictionary<string, object> draft = GetOrCreatePluginDraft(pluginKey);
            foreach (KeyValuePair<string, object> kv in draftValues)
            {
                draft[kv.Key] = OutputPathGuard.CloneValue(kv.Value);
            }
            MarkPluginDirty(pluginKey);
            if (_currentSectionKey == SectionPlugins && string.Equals(_currentPluginKey, pluginKey, StringComparison.OrdinalIgnoreCase))
            {
                RenderCurrentPage();
            }
        }

        /// <summary>
        /// 对全部未保存的重要配置与插件默认值执行严格校验并原子落盘。
        /// 任一字段校验无效时：高亮错误提示、定位首个出错页、禁止覆盖内存与磁盘原值。
        /// </summary>
        public bool TrySaveAll()
        {
            SettingsValidationResult combined = new SettingsValidationResult();
            string firstErrorSection = null;
            string firstErrorPlugin = null;
            Dictionary<string, string> fieldErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. Validate important settings draft if dirty
            ImportantSettingsDraft validatedImportant = null;
            if (_importantDirty)
            {
                validatedImportant = new ImportantSettingsDraft
                {
                    DefaultOutputRoot = _importantDraft.DefaultOutputRoot ?? "",
                    ConflictPolicy = _importantDraft.ConflictPolicy ?? SettingsStore.ConflictAutoSuffix,
                    ProviderPreset = _importantDraft.ProviderPreset ?? "DeepSeek",
                    BaseUrl = _importantDraft.BaseUrl ?? "",
                    Model = _importantDraft.Model ?? "",
                    UpdateApiKey = _importantDraft.UpdateApiKey,
                    PlainApiKey = _importantDraft.PlainApiKey ?? "",
                    ExecutionMode = _importantDraft.ExecutionMode ?? SettingsStore.ModeConfirmBeforeWrite,
                    AiTimeoutSeconds = _importantDraft.AiTimeoutSeconds,
                    AiMaxToolRounds = _importantDraft.AiMaxToolRounds,
                    AiAllowWorkspaceVision = _importantDraft.AiAllowWorkspaceVision
                };

                int parsedTimeout;
                if (!int.TryParse((_timeoutText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTimeout))
                {
                    combined.AddError("aiTimeoutSeconds", "单次请求超时须填写有效整数（" + SettingsStore.MinAiTimeoutSeconds + "–" + SettingsStore.MaxAiTimeoutSeconds + " 秒）。");
                    fieldErrors["aiTimeoutSeconds"] = "须填写 " + SettingsStore.MinAiTimeoutSeconds + " 至 " + SettingsStore.MaxAiTimeoutSeconds + " 之间的整数。";
                    if (firstErrorSection == null) firstErrorSection = SectionAiPolicy;
                }
                else
                {
                    validatedImportant.AiTimeoutSeconds = parsedTimeout;
                }

                int parsedRounds;
                if (!int.TryParse((_maxRoundsText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedRounds))
                {
                    combined.AddError("aiMaxToolRounds", "最大工具调用轮次须填写有效整数（" + SettingsStore.MinAiMaxToolRounds + "–" + SettingsStore.MaxAiMaxToolRounds + "）。");
                    fieldErrors["aiMaxToolRounds"] = "须填写 " + SettingsStore.MinAiMaxToolRounds + " 至 " + SettingsStore.MaxAiMaxToolRounds + " 之间的整数。";
                    if (firstErrorSection == null) firstErrorSection = SectionAiPolicy;
                }
                else
                {
                    validatedImportant.AiMaxToolRounds = parsedRounds;
                }

                SettingsValidationResult impVal = _settings.ValidateImportantDraft(validatedImportant);
                if (!impVal.IsValid)
                {
                    for (int i = 0; i < impVal.Errors.Count; i++)
                    {
                        SettingsValidationError err = impVal.Errors[i];
                        if (!fieldErrors.ContainsKey(err.Field))
                        {
                            combined.AddError(err.Field, err.Message);
                            fieldErrors[err.Field] = err.Message;
                        }
                        if (firstErrorSection == null)
                            firstErrorSection = ResolveSectionForImportantField(err.Field);
                    }
                }
            }

            // 2. Validate every dirty plugin defaults draft BEFORE writing anything
            List<string> dirtyPluginList = new List<string>(_dirtyPlugins);
            for (int i = 0; i < dirtyPluginList.Count; i++)
            {
                string pKey = dirtyPluginList[i];
                Dictionary<string, object> rawDraft = GetOrCreatePluginDraft(pKey);
                SettingsValidationResult pVal = ValidatePluginDraft(pKey, rawDraft);
                if (!pVal.IsValid)
                {
                    for (int e = 0; e < pVal.Errors.Count; e++)
                    {
                        SettingsValidationError err = pVal.Errors[e];
                        string fk = MakePluginFieldKey(pKey, err.Field);
                        combined.AddError(fk, err.Message);
                        if (!fieldErrors.ContainsKey(fk))
                            fieldErrors[fk] = err.Message;
                    }
                    if (firstErrorSection == null)
                    {
                        firstErrorSection = SectionPlugins;
                        firstErrorPlugin = pKey;
                    }
                }
            }

            _lastValidation = combined;

            // Abort atomically if ANY validation error occurred — NEVER overwrite original values!
            if (!combined.IsValid)
            {
                if (!string.IsNullOrEmpty(firstErrorSection))
                {
                    bool needNav = !string.Equals(_currentSectionKey, firstErrorSection, StringComparison.OrdinalIgnoreCase)
                        || (firstErrorSection == SectionPlugins && !string.Equals(_currentPluginKey, firstErrorPlugin ?? "", StringComparison.OrdinalIgnoreCase))
                        || !string.IsNullOrEmpty(GetSearchQuery());
                    if (needNav)
                    {
                        if (_searchBox != null && !string.IsNullOrEmpty(_searchBox.Text))
                            _searchBox.Text = "";
                        NavigateTo(firstErrorSection, firstErrorPlugin);
                    }
                }

                Control firstCtrl = null;
                foreach (KeyValuePair<string, string> kv in fieldErrors)
                {
                    FieldBinding fb;
                    if (_activeFields.TryGetValue(kv.Key, out fb))
                    {
                        UiFeedback.SetFieldState(fb.Control, FieldValidationState.Error, kv.Value, fb.ErrorLabel);
                        if (firstCtrl == null)
                            firstCtrl = fb.Control;
                    }
                }

                if (firstCtrl != null)
                {
                    firstCtrl.Focus();
                    UiMotion.Shake(firstCtrl);
                }

                ShowBanner("校验未通过：" + combined.FirstError + "（原配置已保护，未被覆盖）", ToastLevel.Error);
                SetFooterStatus("DangerBrush", "存在校验错误，原配置未改动");
                UiFeedback.ToastError("保存失败：" + combined.FirstError, this);
                return false;
            }

            // 3. All validations passed -> apply atomically to SettingsStore
            string prevOutputRoot = _settings.DefaultOutputRoot ?? "";

            if (_importantDirty && validatedImportant != null)
            {
                SettingsValidationResult applyVal;
                if (!_settings.TryApplyImportantSettings(validatedImportant, out applyVal, true))
                {
                    _lastValidation = applyVal;
                    ShowBanner("保存失败：" + applyVal.FirstError + "（原配置未改动）", ToastLevel.Error);
                    UiFeedback.ToastError(applyVal.FirstError, this);
                    return false;
                }
            }

            for (int i = 0; i < dirtyPluginList.Count; i++)
            {
                string pKey = dirtyPluginList[i];
                Dictionary<string, object> draft = GetOrCreatePluginDraft(pKey);
                Func<Dictionary<string, object>, SettingsValidationResult> customVal = BuildPluginCustomValidator(pKey);
                SettingsValidationResult pApplyVal;
                if (!_settings.TryUpdatePluginDefaults(pKey, draft, customVal, out pApplyVal, true))
                {
                    _lastValidation = pApplyVal;
                    ShowBanner("保存插件默认设置失败：" + pApplyVal.FirstError, ToastLevel.Error);
                    UiFeedback.ToastError(pApplyVal.FirstError, this);
                    return false;
                }
                _pluginDrafts[pKey] = _settings.GetPluginDefaults(pKey);
            }

            ReloadImportantDraftFromStore();
            _dirtyPlugins.Clear();
            HideBanner();
            UpdateNavVisualStates();
            RenderCurrentPage();
            UpdateFooterState();
            SetFooterStatus("SuccessBrush", "配置已保存");

            string newOutputRoot = _settings.DefaultOutputRoot ?? "";
            if (!string.Equals(prevOutputRoot, newOutputRoot, StringComparison.OrdinalIgnoreCase))
            {
                Action<string> outCb = OutputRootChanged;
                if (outCb != null)
                {
                    try { outCb(_settings.GetEffectiveOutputRoot()); } catch { }
                }
            }

            Action<SettingsStore> savedCb = SettingsSaved;
            if (savedCb != null)
            {
                try { savedCb(_settings); } catch { }
            }

            UiFeedback.ToastSuccess("设置已保存", this);
            return true;
        }

        private SettingsValidationResult ValidatePluginDraft(string pluginKey, Dictionary<string, object> draft)
        {
            SettingsValidationResult res = new SettingsValidationResult();
            IList<PluginSettingSchema> schemas = GetPluginSchemas(pluginKey);
            if (schemas != null && schemas.Count > 0)
            {
                res.Merge(SettingsStore.ValidateAgainstSchemas(schemas, draft));
            }
            res.Merge(SettingsStore.ValidateBuiltInPluginDefaults(pluginKey, draft));

            if (_pluginManager != null)
            {
                IToolPlugin plugin = _pluginManager.Get(pluginKey);
                IToolPluginV2 v2 = plugin as IToolPluginV2;
                if (v2 != null)
                {
                    try
                    {
                        res.Merge(v2.ValidateDefaults(draft));
                    }
                    catch (Exception ex)
                    {
                        res.AddError("plugin", "插件校验异常：" + ex.Message);
                    }
                }
            }
            return res;
        }

        private Func<Dictionary<string, object>, SettingsValidationResult> BuildPluginCustomValidator(string pluginKey)
        {
            if (_pluginManager == null)
                return null;
            IToolPlugin plugin = _pluginManager.Get(pluginKey);
            IToolPluginV2 v2 = plugin as IToolPluginV2;
            if (v2 == null)
                return null;
            return delegate(Dictionary<string, object> candidate)
            {
                return v2.ValidateDefaults(candidate);
            };
        }

        private static string ResolveSectionForImportantField(string field)
        {
            if (string.Equals(field, "defaultOutputRoot", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "conflictPolicy", StringComparison.OrdinalIgnoreCase))
                return SectionFiles;
            if (string.Equals(field, "baseUrl", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "model", StringComparison.OrdinalIgnoreCase))
                return SectionAiConnection;
            return SectionAiPolicy;
        }

        // ==================== Reset Current Page to Defaults ====================

        public void ResetCurrentPageToDefaults()
        {
            if (_currentSectionKey == SectionAppearance)
            {
                bool wasMirrored = _settings.IsMirroredLayout;
                _isApplyingLocalAppearance = true;
                try
                {
                    _settings.ApplyAppearanceOption(SettingsStore.ThemeDark, false, false);
                    _settings.LayoutDockSide = SettingsStore.DockSideRight;
                    _settings.SidebarCollapsed = true;
                    _settings.ConfirmOnCloseBusy = true;
                    try { _settings.Save(); } catch { }
                }
                finally
                {
                    _isApplyingLocalAppearance = false;
                }
                UiMotion.UserReducedMotion = false;
                UiTheme.ApplyTheme(true);
                RaiseAppearanceChanged("reset");
                if (wasMirrored)
                    RaiseLayoutDockSideChanged(ShellDockSide.Right);
                RenderCurrentPage();
                UiFeedback.ToastSuccess("外观已恢复默认（深色主题 · 右侧默认布局，即时生效）", this);
                return;
            }

            if (_currentSectionKey == SectionFiles)
            {
                _importantDraft.DefaultOutputRoot = "";
                _importantDraft.ConflictPolicy = SettingsStore.ConflictAutoSuffix;
                MarkImportantDirty(SectionFiles);
                RenderCurrentPage();
                UiFeedback.ToastInfo("已填入默认输出设置，点击「保存」生效", this);
                return;
            }

            if (_currentSectionKey == SectionAiConnection)
            {
                _importantDraft.ProviderPreset = "DeepSeek";
                _importantDraft.BaseUrl = "https://api.deepseek.com/v1";
                _importantDraft.Model = "deepseek-chat";
                _importantDraft.UpdateApiKey = true;
                _importantDraft.PlainApiKey = "";
                MarkImportantDirty(SectionAiConnection);
                RenderCurrentPage();
                UiFeedback.ToastInfo("已填入默认 AI 连接参数，点击「保存」生效", this);
                return;
            }

            if (_currentSectionKey == SectionAiPolicy)
            {
                _importantDraft.ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;
                _importantDraft.AiTimeoutSeconds = SettingsStore.DefaultAiTimeoutSeconds;
                _importantDraft.AiMaxToolRounds = SettingsStore.DefaultAiMaxToolRounds;
                _importantDraft.AiAllowWorkspaceVision = true;
                _timeoutText = SettingsStore.DefaultAiTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
                _maxRoundsText = SettingsStore.DefaultAiMaxToolRounds.ToString(CultureInfo.InvariantCulture);
                MarkImportantDirty(SectionAiPolicy);
                RenderCurrentPage();
                UiFeedback.ToastInfo("已填入默认执行策略，点击「保存」生效", this);
                return;
            }

            if (_currentSectionKey == SectionPlugins)
            {
                if (!string.IsNullOrEmpty(_currentPluginKey))
                {
                    Dictionary<string, object> factory = GetPluginFactoryDefaults(_currentPluginKey);
                    _pluginDrafts[_currentPluginKey] = OutputPathGuard.CloneDictionary(factory);
                    MarkPluginDirty(_currentPluginKey);
                    RenderCurrentPage();
                    UiFeedback.ToastInfo("已填入该插件出厂默认值，点击「保存」应用于新建任务", this);
                }
                else
                {
                    bool ok = UiFeedback.Confirm(
                        this,
                        "恢复全部插件默认设置",
                        "确定将所有内置及外部插件的新建任务默认值恢复为出厂设置吗？已打开的任务不受影响。",
                        "恢复默认",
                        "取消",
                        false);
                    if (ok)
                    {
                        List<PluginEntryInfo> entries = CollectPluginEntries();
                        for (int i = 0; i < entries.Count; i++)
                        {
                            _settings.ResetPluginDefaults(entries[i].Key, false);
                            _pluginDrafts.Remove(entries[i].Key);
                            _dirtyPlugins.Remove(entries[i].Key);
                        }
                        try { _settings.Save(); } catch { }
                        UpdateNavVisualStates();
                        RenderCurrentPage();
                        UpdateFooterState();
                        UiFeedback.ToastSuccess("全部插件默认值已恢复出厂设置", this);
                    }
                }
            }
        }

        // ==================== Dirty Tracking & Footer Helpers ====================

        private void MarkImportantDirty(string sectionKey)
        {
            _importantDirty = true;
            if (!string.IsNullOrEmpty(sectionKey))
                _dirtySections.Add(sectionKey);
            UpdateNavVisualStates();
            UpdateFooterState();
        }

        private void MarkPluginDirty(string pluginKey)
        {
            if (!string.IsNullOrEmpty(pluginKey))
                _dirtyPlugins.Add(pluginKey);
            UpdateNavVisualStates();
            UpdateFooterState();
        }

        private void DiscardAllUnsavedChanges()
        {
            ReloadImportantDraftFromStore();
            _pluginDrafts.Clear();
            _dirtyPlugins.Clear();
            HideBanner();
            UpdateNavVisualStates();
            RenderCurrentPage();
            UpdateFooterState();
            UiFeedback.ToastInfo("已放弃未保存的更改", this);
        }

        private void UpdateFooterState()
        {
            bool dirty = HasUnsavedChanges;

            // Per 7.0 spec: show bottom action bar ONLY when there are unsaved changes
            if (_unsavedActionBar != null)
            {
                _unsavedActionBar.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_saveBtn != null)
            {
                _saveBtn.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
                _saveBtn.IsEnabled = dirty;
            }

            if (dirty)
            {
                SetFooterStatus("WarningBrush", "有未保存的更改，保存前将执行校验");
            }
            else
            {
                SetFooterStatus("SuccessBrush", "配置已同步");
            }
        }

        private void UpdateFooterTransient(string message, bool isError)
        {
            if (HasUnsavedChanges)
                return;
            SetFooterStatus(isError ? "DangerBrush" : "SuccessBrush", message);
        }

        private void SetFooterStatus(string dotBrushKey, string text)
        {
            if (_footerStatusDot != null)
                _footerStatusDot.SetResourceReference(Shape.FillProperty, dotBrushKey);
            if (_footerStatusText != null)
                _footerStatusText.Text = text ?? "";
        }

        private void ShowBanner(string message, ToastLevel level)
        {
            if (_bannerHost != null && _inlineBanner != null)
            {
                _bannerHost.Visibility = Visibility.Visible;
                _inlineBanner.Show(message, level, null, null, true);
            }
        }

        private void HideBanner()
        {
            if (_inlineBanner != null)
                _inlineBanner.Hide();
            if (_bannerHost != null)
                _bannerHost.Visibility = Visibility.Collapsed;
        }

        // ==================== Visual Row / Card Builders ====================

        private static Border WrapInCard(UIElement child, Thickness margin)
        {
            // 7.0 borderless layout: rely on breathing whitespace & subtle hairlines instead of boxed frames
            Border card = new Border
            {
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Margin = margin,
                Background = Brushes.Transparent,
                Child = child
            };
            return card;
        }

        private static TextBlock BuildGroupTitle(string title, bool topSpacing)
        {
            TextBlock tb = new TextBlock
            {
                Text = title ?? "",
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, topSpacing ? 18 : 6, 0, 4)
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            return tb;
        }

        private static Border BuildSettingRow(
            string label,
            string description,
            UIElement control,
            bool bottomDivider,
            TextBlock errorLabel)
        {
            Border row = new Border
            {
                BorderThickness = bottomDivider ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                Padding = new Thickness(0, 14, 0, 14)
            };
            row.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");

            StackPanel outer = new StackPanel();
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel labelCol = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };

            TextBlock titleTxt = new TextBlock
            {
                Text = label ?? "",
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap
            };
            titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            labelCol.Children.Add(titleTxt);

            if (!string.IsNullOrWhiteSpace(description))
            {
                TextBlock descTxt = new TextBlock
                {
                    Text = description,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                };
                descTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                labelCol.Children.Add(descTxt);
            }

            Grid.SetColumn(labelCol, 0);
            g.Children.Add(labelCol);

            if (control != null)
            {
                FrameworkElement fe = control as FrameworkElement;
                if (fe != null)
                {
                    fe.VerticalAlignment = VerticalAlignment.Center;
                    fe.HorizontalAlignment = HorizontalAlignment.Right;
                }
                Grid.SetColumn(control, 1);
                g.Children.Add(control);
            }

            outer.Children.Add(g);

            if (errorLabel != null)
            {
                errorLabel.Margin = new Thickness(0, 5, 0, 0);
                outer.Children.Add(errorLabel);
            }

            row.Child = outer;
            return row;
        }

        private static CheckBox BuildToggleSwitch(bool isChecked)
        {
            CheckBox cb = new CheckBox
            {
                Content = null,
                IsChecked = isChecked,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            cb.SetResourceReference(FrameworkElement.StyleProperty, "ToggleSwitch");
            return cb;
        }

        private static FrameworkElement BuildUnitInput(TextBox tb, string unit)
        {
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            sp.Children.Add(tb);
            TextBlock u = new TextBlock
            {
                Text = unit,
                FontSize = 12,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            u.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(u);
            return sp;
        }

        private static TextBlock CreateFieldErrorLabel()
        {
            TextBlock tb = new TextBlock
            {
                FontSize = 12,
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            return tb;
        }

        private void RegisterField(string key, Control control, TextBlock errorLabel)
        {
            _activeFields[key] = new FieldBinding { Control = control, ErrorLabel = errorLabel };
        }

        private static string MakePluginFieldKey(string pluginKey, string settingKey)
        {
            return "plugin:" + (pluginKey ?? "") + ":" + (settingKey ?? "");
        }

        private static void SelectComboByTag(ComboBox combo, string tagValue)
        {
            if (combo == null) return;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                ComboBoxItem item = combo.Items[i] as ComboBoxItem;
                if (item != null && item.Tag != null
                    && string.Equals(item.Tag.ToString(), tagValue, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (combo.Items.Count > 0)
                combo.SelectedIndex = 0;
        }

        private static string FormatRangeHint(PluginSettingSchema schema)
        {
            string unit = string.IsNullOrWhiteSpace(schema.Unit) ? "" : (" " + schema.Unit);
            if (schema.MinValue.HasValue && schema.MaxValue.HasValue)
            {
                return "有效范围 " + schema.MinValue.Value.ToString(CultureInfo.InvariantCulture)
                    + " – " + schema.MaxValue.Value.ToString(CultureInfo.InvariantCulture) + unit;
            }
            if (schema.MinValue.HasValue)
                return "最小值 " + schema.MinValue.Value.ToString(CultureInfo.InvariantCulture) + unit;
            if (schema.MaxValue.HasValue)
                return "最大值 " + schema.MaxValue.Value.ToString(CultureInfo.InvariantCulture) + unit;
            return "";
        }

        private static bool TryGetDictValue(Dictionary<string, object> dict, string key, out object value)
        {
            value = null;
            if (dict == null || string.IsNullOrEmpty(key)) return false;
            if (dict.TryGetValue(key, out value)) return true;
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

        private static int GetDictInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object raw;
            int val;
            if (TryGetDictValue(dict, key, out raw) && OutputPathGuard.TryConvertInt(raw, out val))
                return val;
            return fallback;
        }

        private static bool GetDictBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object raw;
            bool val;
            if (TryGetDictValue(dict, key, out raw) && OutputPathGuard.TryConvertBool(raw, out val))
                return val;
            return fallback;
        }

        private void RaiseAppearanceChanged(string key)
        {
            Action<string> cb = AppearanceChanged;
            if (cb != null)
            {
                try { cb(key); } catch { }
            }
        }

        private void RaiseLayoutDockSideChanged(ShellDockSide side)
        {
            Action<ShellDockSide> cb = LayoutDockSideChanged;
            if (cb != null)
            {
                try { cb(side); } catch { }
            }
        }

        private void TryOpenDirectory(string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir))
                    return;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                UiFeedback.ToastError("无法打开目录：" + ex.Message, this);
            }
        }
    }
}
