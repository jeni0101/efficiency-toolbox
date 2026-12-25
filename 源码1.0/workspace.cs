using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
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
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.AI;
using Toolbox.Core;
using Toolbox.Extractor;
using Toolbox.Plugins;

partial class Studio
{
    sealed class StudioPluginHost : IPluginHostV2, IDielineDesignBridge, IAiWorkspaceInspector, IAiActivityHost, IAiConversationBridge, IArtBridge, ISerialBridge, IProofBridge
    {
        readonly Studio _studio;

        public StudioPluginHost(Studio studio)
        {
            _studio = studio;
        }

        // ---------------- IAiActivityHost ----------------
        public bool IsAiBusy { get { return _studio.IsAiActivityBusy; } }
        public string CurrentAiPhaseText { get { return _studio.CurrentAiActivityPhaseText; } }

        public event Action<bool, string> AiActivityChanged
        {
            add { _studio.AiActivityChanged += value; }
            remove { _studio.AiActivityChanged -= value; }
        }

        public void RequestStopAiTurn()
        {
            _studio.RequestStopAiTurnFromHost();
        }

        // ---------------- IAiConversationBridge ----------------
        public bool SendPromptToMainAi(string prompt, IList<string> attachmentPaths, bool autoSend)
        {
            return _studio.SubmitPromptFromPlugin(prompt, attachmentPaths, autoSend);
        }

        public bool IsMainAiConfigured()
        {
            return _studio.IsOnlineAiReady();
        }

        // ---------------- IPluginHost / IPluginHostV2 ----------------
        public Window OwnerWindow { get { return _studio.win; } }

        public string OutputRoot
        {
            get { return _studio.root; }
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                _studio.SetGlobalOutputRoot(value, false);
            }
        }

        public SettingsStore Settings { get { return _studio.settings; } }
        public PluginManager PluginManager { get { return _studio.pluginManager; } }
        public IToolTaskSession ActiveSession { get { return _studio.ActiveSession; } }

        public void Navigate(string pluginKey)
        {
            _studio.SelectPage(string.IsNullOrWhiteSpace(pluginKey) ? "home" : pluginKey);
        }

        public void OpenAnotherWindow(string pluginKey)
        {
            if (string.IsNullOrWhiteSpace(pluginKey)
                || string.Equals(pluginKey, "home", StringComparison.OrdinalIgnoreCase)
                || string.Equals(pluginKey, "ai", StringComparison.OrdinalIgnoreCase))
            {
                _studio.SelectPage("home");
            }
            else
            {
                _studio.CreateNewTask(pluginKey, null);
            }
        }

        public void OpenPath(string path)
        {
            _studio.Launch(path);
        }

        public void NotifyStatus(string message)
        {
            _studio.NotifyTopStatus(message);
        }

        public object GetSettings()
        {
            return _studio.settings;
        }

        public IToolTaskSession OpenOrFocusTool(string pluginKey)
        {
            return _studio.OpenOrFocusTool(pluginKey);
        }

        public IToolTaskSession CreateNewTask(string pluginKey, ToolPrefillPayload prefill = null)
        {
            return _studio.CreateNewTask(pluginKey, prefill);
        }

        public IToolTaskSession GetTaskSession(string taskId)
        {
            return _studio.pluginManager != null ? _studio.pluginManager.GetSession(taskId) : null;
        }

        public void CloseTask(string taskId)
        {
            _studio.CloseTask(taskId);
        }

        public void OpenHelp(string topicId)
        {
            _studio.OpenHelp(topicId);
        }

        public void OpenSettings(string sectionKey = null, string pluginKey = null)
        {
            _studio.OpenSettings(sectionKey, pluginKey);
        }

        public Dictionary<string, object> GetPluginDefaults(string pluginKey)
        {
            return _studio.settings != null
                ? _studio.settings.GetPluginDefaults(pluginKey)
                : SettingsStore.GetFactoryPluginDefaults(pluginKey);
        }

        public SettingsValidationResult SavePluginDefaults(string pluginKey, Dictionary<string, object> values)
        {
            if (_studio.settings == null)
                return SettingsValidationResult.Fail("settings", "设置存储尚未初始化。");

            SettingsValidationResult validation;
            Func<Dictionary<string, object>, SettingsValidationResult> validator = _studio.pluginManager != null
                ? (Func<Dictionary<string, object>, SettingsValidationResult>)delegate(Dictionary<string, object> cand)
                {
                    return _studio.pluginManager.ValidatePluginDefaults(pluginKey, cand);
                }
                : null;

            _studio.settings.TryUpdatePluginDefaults(pluginKey, values, validator, out validation, true);
            return validation ?? SettingsValidationResult.Valid();
        }

        public void RecordRecentTask(RecentTaskRecord record)
        {
            _studio.RecordRecentTask(record);
        }

        public void ShowToast(string message, string level = "info")
        {
            UiFeedback.ShowToast(message, level, 0, null, null, _studio.win);
        }

        // ---------------- IDielineDesignBridge ----------------
        public DielineDesignSnapshot CaptureActiveDielineSnapshot(int blueprintMaxEdgePx = 1280)
        {
            var bridge = _studio.pluginManager != null
                ? _studio.pluginManager.Get("dieline") as IDielineDesignBridge
                : null;
            if (bridge == null)
                return DielineDesignSnapshot.Empty("包装刀线插件未加载。");
            return bridge.CaptureActiveDielineSnapshot(blueprintMaxEdgePx);
        }

        public DielineDesignSnapshot LoadDielineFromJson(string json, int blueprintMaxEdgePx = 1280)
        {
            var bridge = _studio.pluginManager != null
                ? _studio.pluginManager.Get("dieline") as IDielineDesignBridge
                : null;
            if (bridge == null)
                return DielineDesignSnapshot.Empty("包装刀线插件未加载。");
            return bridge.LoadDielineFromJson(json, blueprintMaxEdgePx);
        }

        // ---------------- IAiWorkspaceInspector ----------------
        public Dictionary<string, object> CaptureLiveWorkspaceState()
        {
            return _studio.CaptureLiveWorkspaceState();
        }

        public string FormatLiveWorkspaceContextForPrompt()
        {
            return _studio.FormatLiveWorkspaceContextForPrompt();
        }

        public AiUiScreenshot CaptureWorkspaceScreenshot(string target = "active", int maxEdgePx = 1152)
        {
            return _studio.CaptureWorkspaceScreenshot(target, maxEdgePx);
        }

        public void SetThemeMode(string themeMode)
        {
            _studio.SetThemeMode(themeMode);
        }

        public Dictionary<string, object> ManageWorkspaceTabs(string action, string pluginKey, string taskId)
        {
            return _studio.ManageWorkspaceTabs(action, pluginKey, taskId);
        }

        // ---------------- IArtBridge (delegated to active ExtractorSession) ----------------
        public FrameworkElement GetEditorView()
        {
            IToolTaskSession s = _studio.OpenOrFocusTool("art");
            return s != null ? s.View : null;
        }

        bool IArtBridge.IsBusy { get { return _studio.ArtBusy; } }
        public int ItemCount { get { return _studio.ArtItemCount; } }
        public string LastOutputDir { get { return _studio.ArtLastOutputDir; } }

        public void AddFiles(string[] paths) { _studio.Add(paths); }
        public void ClearQueue() { _studio.ArtClearQueue(); }

        public void Configure(
            int? pageScope, int? scale, int? defaultInkStyle,
            bool? splitLogo, bool? smooth, bool? folders, bool? positions, string outputRoot)
        {
            _studio.ArtConfigure(pageScope, scale, defaultInkStyle, splitLogo, smooth, folders, positions, outputRoot);
        }

        public Dictionary<string, object> InspectQueue() { return _studio.ArtInspectQueue(); }

        public Task<Dictionary<string, object>> RunExportAsync(Action<string> progress, CancellationToken ct)
        {
            return _studio.ArtRunExportAsync(progress, ct);
        }

        public void StopExport() { _studio.ArtStop(); }

        // ---------------- ISerialBridge ----------------
        SerialTool.Studio EnsureSerial()
        {
            return _studio.ResolveOrCreateSerialStudio();
        }

        FrameworkElement ISerialBridge.GetView() { return EnsureSerial().View; }
        bool ISerialBridge.IsBusy { get { var s = _studio.ResolveActiveSerialStudio(); return s != null && s.Busy; } }

        string ISerialBridge.OutputRoot
        {
            get { var s = _studio.ResolveActiveSerialStudio(); return s != null ? s.OutputRoot : _studio.root; }
            set { if (!string.IsNullOrWhiteSpace(value)) EnsureSerial().OutputRoot = value; }
        }

        string ISerialBridge.LastOutputDir { get { var s = _studio.ResolveActiveSerialStudio(); return s != null ? s.LastOutputDir : null; } }
        string ISerialBridge.LastStatus { get { var s = _studio.ResolveActiveSerialStudio(); return s != null ? s.LastStatus : ""; } }
        string ISerialBridge.LastHint { get { var s = _studio.ResolveActiveSerialStudio(); return s != null ? s.LastHint : ""; } }

        public SerialTool.Job BuildSpec() { return EnsureSerial().BuildSpec(); }
        public void ApplySpec(SerialTool.Job spec, bool refresh) { EnsureSerial().ApplySpec(spec, refresh); }
        public void LoadDefaults(bool numeric) { EnsureSerial().LoadDefaults(numeric); }
        public void RefreshPreview(int desiredPage) { EnsureSerial().RefreshPreview(desiredPage); }
        public Task<string> ExportAsync(bool silentErrors, Action<int, int> onProgress, CancellationToken ct)
        {
            return EnsureSerial().ExportAsync(silentErrors, onProgress, ct);
        }
        void ISerialBridge.Stop() { var s = _studio.ResolveActiveSerialStudio(); if (s != null) s.Stop(); }

        // ---------------- IProofBridge ----------------
        ProofPanel EnsureProof()
        {
            return _studio.ResolveOrCreateProofPanel();
        }

        FrameworkElement IProofBridge.GetView() { return EnsureProof().View; }
        bool IProofBridge.IsBusy { get { var p = _studio.ResolveActiveProofPanel(); return p != null && p.Busy; } }
        public string BeforeFile { get { var p = _studio.ResolveActiveProofPanel(); return p != null ? p.BeforeFile : null; } }
        public string AfterFile { get { var p = _studio.ResolveActiveProofPanel(); return p != null ? p.AfterFile : null; } }

        string IProofBridge.OutputRoot
        {
            get { var p = _studio.ResolveActiveProofPanel(); return p != null ? p.OutputRoot : _studio.root; }
            set { if (!string.IsNullOrWhiteSpace(value)) EnsureProof().OutputRoot = value; }
        }

        public int CompareMode { get { return EnsureProof().CompareMode; } set { EnsureProof().CompareMode = value; } }
        public bool AutoAlign { get { return EnsureProof().AutoAlign; } set { EnsureProof().AutoAlign = value; } }
        public bool UseOcr { get { return EnsureProof().UseOcr; } set { EnsureProof().UseOcr = value; } }
        public void SetFiles(string oldFile, string newFile) { EnsureProof().Set(oldFile, newFile); }
        public void ViewResult(int pageNumber, string viewMode, int regionIndex) { EnsureProof().ViewResult(pageNumber, viewMode, regionIndex); }

        public Dictionary<string, object> GetLastResultSnapshot()
        {
            var p = _studio.ResolveActiveProofPanel();
            return p == null ? null : p.GetResultSnapshot();
        }

        public async Task<Dictionary<string, object>> RunCompareAsync(Action<string> progress, CancellationToken ct)
        {
            var panel = EnsureProof();
            ProofJob job = await panel.RunAsync(progress, true, ct);
            return job == null ? null : panel.GetResultSnapshot(job);
        }

        void IProofBridge.Stop() { var p = _studio.ResolveActiveProofPanel(); if (p != null) p.Stop(); }
    }

    sealed class SidebarNavItem
    {
        public string Key;
        public string Name;
        public string Category;
        public string IconGeoKey;
        public string Shortcut;
        public IToolPlugin Plugin;
        public Border RootBorder;
        public Border ActiveEdgeBar;
        public Border CirclePill;
        public Grid RowGrid;
        public Grid IconHost;
        public Border BadgeWrap;
        public Ellipse RunningDot;
        public StackPanel TextStack;
        public TextBlock TitleText;
        public TextBlock BadgeText;
        public TextBlock ShortcutText;
        public Button NewTaskBtn;
        public bool IsHovered;
        public bool IsKeyboardFocused;
    }

    sealed class PaletteEntry
    {
        public string Title;
        public string Subtitle;
        public string Badge;
        public string IconGeoKey;
        public Action Run;
    }

    internal SettingsStore settings;
    internal PluginManager pluginManager;
    internal AiOrchestrator aiOrchestrator;
    internal IList<IAiTool> workspaceTools;
    StudioPluginHost pluginHost;
    ShellLayoutController shellLayout;
    TabSplitHost tabSplitHost;
    SerialTool.Studio serial;

    // Single unified AI view & shared Help/Settings instances
    FrameworkElement unifiedAiView;
    TabItemModel helpTab;
    HelpCenterView helpView;
    SettingsWindow settingsWin;
    WorkspaceLayoutSnapshot savedWorkspaceSnapshot;

    // Track per-session slot titles so single tab = "文版提取" and 2+ tabs = "文版提取 · A", "文版提取 · B"
    readonly Dictionary<string, string> sessionSlotTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    readonly List<SidebarNavItem> navItems = new List<SidebarNavItem>();
    SidebarNavItem homeNavItem;
    readonly List<PaletteEntry> paletteEntries = new List<PaletteEntry>();

    string current = "home";
    string workingFocusTaskId;
    string transientStatus;
    DateTime transientStatusUntil;
    bool sidebarCollapsed = true;
    bool isSidebarVisuallyExpanded = false;
    bool aiDockVisibleInWorkspace = true;
    bool userToggledAiDockInWorkspace = false;
    double customAiDockWidth = 0.0; // 0 = follow CompactWidth; otherwise clamped 300..640 DIP
    bool isDraggingAiSplitter = false;
    bool? lastReportedAiPanelWide = null;
    string pluginFilterQuery = "";
    string overlayFilterQuery = "";
    bool isPaletteImeComposing = false;
    bool isEnteringAiOrWorkspace = false;
    bool isMirroredLayoutAnimating = false;
    int mirrorLayoutAnimSeq = 0;

    const double AiDockAutoHideBreakpoint = 1180.0;
    const double MinWorkspaceToolWidthWithAi = 540.0;
    const double AiDockStandardToggleWidth = 340.0;
    const double AiDockWideToggleWidth = 540.0;
    const double AiDockWideThreshold = 460.0;
    const double AiSplitterWidth = 6.0;
    const int WM_NCLBUTTONDOWN = 0x00A1;
    const int HTLEFT = 10;
    const int HTRIGHT = 11;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public event Action<bool> AiPanelWideChanged;
    public event Action<bool, string> AiActivityChanged;

    bool lastBroadcastAiBusy = false;
    string lastBroadcastAiPhase = "";

    internal bool IsAiActivityBusy
    {
        get { return lastBroadcastAiBusy || IsAiTurnActive; }
    }

    internal string CurrentAiActivityPhaseText
    {
        get { return lastBroadcastAiPhase ?? ""; }
    }

    internal void RequestStopAiTurnFromHost()
    {
        if (win != null && !win.Dispatcher.HasShutdownStarted)
        {
            if (win.Dispatcher.CheckAccess())
                CancelActiveAiTurn();
            else
                win.Dispatcher.BeginInvoke(new Action(delegate { CancelActiveAiTurn(); }));
        }
        else
        {
            CancelActiveAiTurn();
        }
    }

    void WireAiActivityBroadcast()
    {
        if (aiOrchestrator == null)
            return;

        aiOrchestrator.Updated += delegate(AiTurnUpdate update)
        {
            if (update == null)
                return;

            if (update.Kind == AiTurnUpdateKind.ConversationReset
                || update.Kind == AiTurnUpdateKind.ConversationRestored)
            {
                DispatchAiActivityChange(false, "");
                return;
            }

            if (update.Kind == AiTurnUpdateKind.BusyChanged)
            {
                if (update.IsBusy)
                {
                    string startPhase = NormalizeAiPhaseText(update.StatusText, "正在分析需求…");
                    DispatchAiActivityChange(true, startPhase);
                }
                else
                {
                    DispatchAiActivityChange(false, "");
                }
                return;
            }

            if (update.Kind == AiTurnUpdateKind.StatusChanged)
            {
                bool busy = update.IsBusy || IsAiTurnActive;
                if (busy)
                {
                    string phase = NormalizeAiPhaseText(update.StatusText, lastBroadcastAiPhase);
                    DispatchAiActivityChange(true, string.IsNullOrWhiteSpace(phase) ? "思考设计方案…" : phase);
                }
                else if (lastBroadcastAiBusy)
                {
                    DispatchAiActivityChange(false, "");
                }
                return;
            }

            if (update.Kind == AiTurnUpdateKind.StreamingUpdated
                || update.Kind == AiTurnUpdateKind.EntryAdded
                || update.Kind == AiTurnUpdateKind.EntryUpdated)
            {
                bool busy = update.IsBusy || (aiOrchestrator != null && aiOrchestrator.IsBusy);
                if (!busy)
                {
                    if (lastBroadcastAiBusy && !IsAiTurnActive)
                        DispatchAiActivityChange(false, "");
                    return;
                }

                string derived = ExtractPhaseTextFromTurnUpdate(update);
                if (!string.IsNullOrWhiteSpace(derived))
                    DispatchAiActivityChange(true, derived);
                else if (!lastBroadcastAiBusy)
                    DispatchAiActivityChange(true, "思考设计方案…");
            }
        };
    }

    void DispatchAiActivityChange(bool isBusy, string phaseText)
    {
        string normalizedPhase = isBusy ? (phaseText ?? "").Trim() : "";
        if (isBusy && string.IsNullOrEmpty(normalizedPhase))
            normalizedPhase = "思考设计方案…";

        Action apply = delegate
        {
            if (lastBroadcastAiBusy == isBusy
                && string.Equals(lastBroadcastAiPhase, normalizedPhase, StringComparison.Ordinal))
                return;

            lastBroadcastAiBusy = isBusy;
            lastBroadcastAiPhase = normalizedPhase;

            Action<bool, string> handler = AiActivityChanged;
            if (handler != null)
            {
                try { handler(isBusy, normalizedPhase); }
                catch { }
            }
        };

        if (win != null && !win.Dispatcher.HasShutdownStarted)
        {
            if (win.Dispatcher.CheckAccess())
                apply();
            else
                win.Dispatcher.BeginInvoke(apply);
        }
        else
        {
            apply();
        }
    }

    static string ExtractPhaseTextFromTurnUpdate(AiTurnUpdate update)
    {
        if (update == null)
            return "";

        AiChatEntry entry = update.Entry;
        if (entry != null)
        {
            if (entry.OperationSteps != null && entry.OperationSteps.Count > 0)
            {
                for (int i = entry.OperationSteps.Count - 1; i >= 0; i--)
                {
                    AiOperationStep st = entry.OperationSteps[i];
                    if (st != null && st.IsRunning)
                    {
                        string toolLabel = MapAiToolNameToCollabPhase(st.ToolName, st.DisplayLabel);
                        if (!string.IsNullOrWhiteSpace(toolLabel))
                            return toolLabel;
                    }
                }
            }

            if (entry.CardKind == AiCardKind.ToolTrace && !string.IsNullOrWhiteSpace(entry.ToolName))
            {
                string mapped = MapAiToolNameToCollabPhase(entry.ToolName, entry.Text);
                if (!string.IsNullOrWhiteSpace(mapped))
                    return mapped;
            }

            if (!string.IsNullOrWhiteSpace(entry.LiveStatusText))
                return NormalizeAiPhaseText(entry.LiveStatusText, "");

            if (entry.IsThinkingLive)
                return "思考设计方案…";
        }

        if (!string.IsNullOrWhiteSpace(update.StatusText))
            return NormalizeAiPhaseText(update.StatusText, "");

        return "";
    }

    static string MapAiToolNameToCollabPhase(string toolName, string fallbackLabel)
    {
        if (!string.IsNullOrWhiteSpace(toolName))
        {
            string k = toolName.Trim().ToLowerInvariant();
            if (k == "packdesign_inquire_brief") return "分析包装需求并拟定方案";
            if (k == "packdesign_sync_dieline") return "同步当前包装刀线";
            if (k == "packdesign_configure") return "调整包装设计与配色";
            if (k == "packdesign_render_flat") return "渲染 2D 刀线平面稿";
            if (k == "packdesign_generate_image") return "生成高清包装效果图";
            if (k == "ui_inspect_workspace") return "复核画面细节与状态";
            if (k == "dieline_generate" || k == "dieline_preview") return "生成包装刀线结构";
            if (k == "dieline_update") return "调整包装刀线参数";
            if (k == "dieline_inspect") return "检查包装刀线工艺";
            if (k == "dieline_autofix") return "优化刀线结构工艺";
            if (k == "dieline_recommend" || k == "dieline_search_boxes") return "匹配推荐包装盒型";
            if (k == "dieline_export") return "导出包装刀线文件";
        }

        return NormalizeAiPhaseText(fallbackLabel, "");
    }

    static string NormalizeAiPhaseText(string raw, string fallback)
    {
        string s = (raw ?? "").Trim();
        if (string.IsNullOrEmpty(s))
            return fallback ?? "";
        if (string.Equals(s, "就绪", StringComparison.Ordinal))
            return fallback ?? "";

        if (s.IndexOf("packdesign_inquire_brief", StringComparison.OrdinalIgnoreCase) >= 0)
            return "分析包装需求并拟定方案";
        if (s.IndexOf("packdesign_sync_dieline", StringComparison.OrdinalIgnoreCase) >= 0)
            return "同步当前包装刀线";
        if (s.IndexOf("packdesign_configure", StringComparison.OrdinalIgnoreCase) >= 0)
            return "调整包装设计与配色";
        if (s.IndexOf("packdesign_render_flat", StringComparison.OrdinalIgnoreCase) >= 0)
            return "渲染 2D 刀线平面稿";
        if (s.IndexOf("packdesign_generate_image", StringComparison.OrdinalIgnoreCase) >= 0)
            return "生成高清包装效果图";

        if (s.Length > 26)
            s = s.Substring(0, 25) + "…";
        return s;
    }

    static Window focused;
    static readonly List<Studio> sessions = new List<Studio>();
    static int sequence;
    readonly int serialId = ++sequence;
    readonly DispatcherTimer activity = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };

    public string CurrentPage { get { return current; } }
    public bool IsSidebarCollapsed { get { return sidebarCollapsed; } }
    public bool IsCompactMode { get { return shellLayout == null || shellLayout.IsCompact; } }
    public bool IsAiDockVisible { get { return IsCompactMode || aiDockVisibleInWorkspace; } }
    public bool IsSidebarOverlayOpen { get { return IsOverlayVisible("SidebarOverlayHost"); } }
    public bool IsNarrowHelpOpen { get { return IsOverlayVisible("NarrowHelpHost"); } }
    public ShellDockSide DockSide
    {
        get
        {
            if (shellLayout != null) return shellLayout.DockSide;
            return settings != null ? settings.GetShellDockSide() : ShellDockSide.Right;
        }
    }
    public bool IsMirroredLayout { get { return DockSide == ShellDockSide.Left; } }
    public ShellLayoutController ShellLayout { get { return shellLayout; } }
    public TabSplitHost TabHost { get { return tabSplitHost; } }
    public SettingsWindow ActiveSettingsWindow { get { return settingsWin; } }
    public HelpCenterView ActiveHelpView { get { return helpView; } }

    public IToolTaskSession ActiveSession
    {
        get
        {
            if (tabSplitHost == null || tabSplitHost.ActiveTab == null) return null;
            return tabSplitHost.ActiveTab.Tag as IToolTaskSession;
        }
    }

    public Studio()
    {
        UiTheme.EnsureLoaded();
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("view.xaml"))
        {
            if (stream == null)
                throw new InvalidOperationException("Embedded resource 'view.xaml' was not found.");
            win = (Window)XamlReader.Load(stream);
        }

        Action toggleMax = delegate
        {
            if (IsCompactMode) return; // Compact mode does not maximize
            win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        };

        Click("Close", delegate { win.Close(); });
        Click("Min", delegate { win.WindowState = WindowState.Minimized; });
        Click("Max", toggleMax);

        var titleBar = Get<Border>("TitleBar");
        if (titleBar != null)
        {
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject, titleBar)) return;
                if (e.ClickCount == 2)
                {
                    if (!IsCompactMode) toggleMax();
                }
                else if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { win.DragMove(); } catch { }
                }
            };
        }

        UiFeedback.AttachToastHost(win, Get<Grid>("ToastOverlayHost"));
        SetupTools();
    }

    static bool IsInsideInteractiveControl(DependencyObject source, DependencyObject stopAt)
    {
        var cur = source;
        while (cur != null && cur != stopAt)
        {
            if (cur is ButtonBase || cur is TextBoxBase) return true;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return false;
    }

    public static int Open(string[] args)
    {
        bool first;
        using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ToolboxIdentity.SingleInstanceEventName, out first))
        {
            if (!first && args.Length == 0)
            {
                activate.Set();
                return 0;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            UiTheme.EnsureLoaded();
            var st = new Studio();
            if (args.Length > 0)
            {
                st.OpenOrFocusTool("art");
                st.win.Loaded += async delegate
                {
                    st.Add(args);
                    if (st.items.Count > 0) await st.Run();
                };
            }
            var listener = first ? ThreadPool.RegisterWaitForSingleObject(activate, (state, timedOut) =>
            {
                if (!app.Dispatcher.HasShutdownStarted)
                {
                    app.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var w = focused ?? app.Windows.Cast<Window>().LastOrDefault();
                        if (w == null) return;
                        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                        w.Activate();
                    }));
                }
            }, null, Timeout.Infinite, false) : null;
            try
            {
                return app.Run(st.win);
            }
            finally
            {
                if (listener != null) listener.Unregister(null);
            }
        }
    }

    void SetupTools()
    {
        SerialTool.Studio.LoadCodec();

        // 1. Load persistent settings (7.0 migration & validation)
        settings = SettingsStore.Load();
        UiMotion.UserReducedMotion = settings.ReduceMotion;
        string effectiveRoot = settings.GetEffectiveOutputRoot();
        if (!string.IsNullOrWhiteSpace(effectiveRoot))
            root = effectiveRoot;

        UiTheme.EnsureLoaded();
        UiTheme.AttachDictionary(win.Resources);
        bool dark = settings.ResolveEffectiveDarkTheme();
        UiTheme.ApplyTheme(dark);

        // Sidebar text preference (ONLY applied in wide Workspace mode; independent of Compact/Workspace!)
        sidebarCollapsed = settings.SidebarCollapsed;
        customAiDockWidth = settings.AiDockWidth;

        // 2. First-frame docked 360 DIP Compact layout BEFORE Window.Show() (honors persisted Right/Left dock side)
        shellLayout = new ShellLayoutController(win, settings);
        shellLayout.InitializeCompactBeforeShow();
        shellLayout.ApplyDwmWindowChrome(dark);
        shellLayout.ModeChanged += OnShellModeChanged;
        shellLayout.TransitionCompleted += OnShellTransitionCompleted;
        shellLayout.DockSideChanged += OnShellDockSideChanged;
        shellLayout.DockSideTransitionCompleted += OnShellDockSideTransitionCompleted;
        shellLayout.CompactWidthChanged += delegate
        {
            NotifyAiPanelWideChangedIfNeeded();
        };
        shellLayout.WorkspaceRightDockTotalWidthProvider = ComputeWorkspaceRightDockTotalWidth;

        settings.Changed += OnSettingsStoreChanged;
        UiTheme.ThemeChanged += delegate(bool isDarkNow)
        {
            if (win != null && !win.Dispatcher.HasShutdownStarted)
            {
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (shellLayout != null) shellLayout.ApplyDwmWindowChrome(isDarkNow);
                    UpdateWindowFrameBorderForState();
                    PopulateChromeIcons();
                    RefreshNavVisualStates();
                    RefreshAiThemeVisuals();
                    if (tabSplitHost != null) tabSplitHost.RefreshThemeVisuals();
                    if (IsSidebarOverlayOpen) RebuildSidebarOverlayList();
                    RefreshQueueThemeColors();
                }));
            }
        };

        // 3. Initialize single-pane multi-tab engine (tool tabs ONLY — AI never lives inside TabSplitHost)
        // NOTE: Intentionally NO curved UIElement.Clip on WorkspaceHost / AiDockClipHost so ClearType stays 100% hardware-sharp!
        tabSplitHost = new TabSplitHost(Get<StackPanel>("TopTabStrip"), Get<Grid>("WorkspaceHost"));
        tabSplitHost.ActiveTabChanged += OnActiveTabChanged;
        tabSplitHost.TabClosing += OnTabClosing;
        tabSplitHost.TabClosed += OnTabClosed;

        // 4. Initialize plugin host & plugin discovery
        pluginHost = new StudioPluginHost(this);
        pluginManager = new PluginManager();
        pluginManager.DiscoverAndInitialize(pluginHost);

        // 5. Initialize AI tools & orchestrator
        workspaceTools = WorkspaceTools.Create(pluginHost, pluginManager);
        aiOrchestrator = new AiOrchestrator(pluginManager, settings, workspaceTools, null);
        WireAiActivityBroadcast();

        // 6. Mount SINGLE unified AI view inside AiCompactHost (never duplicated!)
        unifiedAiView = BuildHomeView();
        var aiHost = Get<Grid>("AiCompactHost");
        if (aiHost != null && unifiedAiView != null)
        {
            aiHost.Children.Clear();
            aiHost.Children.Add(unifiedAiView);
        }

        // 7. Build Edge Navigation Rail, Overlays, Chrome Icons & Initial Dock Direction
        BuildPrimaryNavItems();
        RebuildPluginSidebar();
        InitializeCommandPalette();
        InitializeEnvCheckOverlay();
        InitializeSidebarOverlay();
        PopulateChromeIcons();
        ApplyMirroredLayoutVisuals(DockSide);
        SyncShellChromeForMode(ShellWindowMode.Compact, false);

        // 8. Wire topbar, sidebar, narrow help & resize grip controls
        Click("NewTabBtn", ShowNewTabMenu);
        Click("CmdPaletteBtn", OpenCommandPalette);
        Click("DrawerCollapseBtn", delegate { SelectPage("home"); });
        Click("TopStatusPill", delegate
        {
            if (!string.IsNullOrEmpty(workingFocusTaskId))
                ActivateTaskById(workingFocusTaskId);
        });
        Click("NavMirrorLayoutBtn", delegate { ToggleMirroredLayout(true); });
        Click("NavThemeBtn", ToggleTheme);
        Click("NavHelpBtn", OnNavHelpClicked);
        Click("NavSettingsBtn", delegate { OpenSettings(null, null); });
        Click("NarrowHelpBackBtn", CloseNarrowHelpOverlay);
        WireAiDockSplitter();
        WireCompactResizeGrip();

        var filterBox = Get<TextBox>("PluginFilterBox");
        if (filterBox != null)
        {
            filterBox.TextChanged += delegate
            {
                pluginFilterQuery = filterBox.Text ?? "";
                var hint = Get<TextBlock>("PluginFilterHint");
                if (hint != null) hint.Visibility = string.IsNullOrEmpty(pluginFilterQuery) ? Visibility.Visible : Visibility.Collapsed;
                RebuildPluginSidebar();
            };
        }

        // 9. Global drag/drop, responsive layout, keyboard shortcuts
        win.PreviewDragOver += OnShellPreviewDragOver;
        win.PreviewDrop += OnShellPreviewDrop;
        win.SizeChanged += delegate
        {
            if (shellLayout != null && (shellLayout.IsApplyingBounds || shellLayout.IsTransitioning)) return;
            UpdateResponsiveChrome();
        };
        win.PreviewKeyDown += OnShellPreviewKeyDown;

        // 10. Focus AI input cleanly on first render & surface any settings migration/key warnings
        win.ContentRendered += delegate
        {
            if (IsCompactMode && !IsNarrowHelpOpen && !IsSidebarOverlayOpen && !IsOverlayVisible("CommandPaletteOverlay"))
            {
                try { FocusAiInput(); } catch { }
            }
            SurfaceStartupSettingsDiagnostics();
        };

        // 11. Safe window close check across all live sessions (even while in Compact AI mode!)
        win.Closing += OnWindowClosing;
        win.Activated += delegate { focused = win; };
        win.StateChanged += delegate
        {
            UpdateMaxWindowIcon();
            UpdateWindowFrameBorderForState();
        };
        win.Closed += delegate
        {
            activity.Stop();
            ++ticket;
            if (settingsWin != null)
            {
                try { settingsWin.Close(); } catch { }
                settingsWin = null;
            }
            if (pluginManager != null) pluginManager.CloseAllSessions();
            sessions.Remove(this);
            if (focused == win) focused = null;
            foreach (var other in sessions) other.RefreshWork();
        };

        sessions.Add(this);
        activity.Tick += delegate { RefreshWork(); };
        activity.Start();
        UpdateWindowTitle();
    }

    void SurfaceStartupSettingsDiagnostics()
    {
        if (settings == null) return;
        if (settings.MigrationFailed && !string.IsNullOrWhiteSpace(settings.MigrationError))
        {
            UiFeedback.ToastWarning("旧版配置迁移未完成（已保留原文件）：" + settings.MigrationError, win);
        }
        else if (settings.HasLoadError && !string.IsNullOrWhiteSpace(settings.LoadError))
        {
            UiFeedback.ToastWarning("配置读取异常（已保留原文件）：" + settings.LoadError, win);
        }
        else if (!settings.CheckApiKeyReadability() && !string.IsNullOrWhiteSpace(settings.ApiKeyWarning))
        {
            UiFeedback.ToastWarning(settings.ApiKeyWarning, win);
        }
    }

    void UpdateWindowFrameBorderForState()
    {
        var frame = Get<Border>("WindowFrameRoot");
        if (frame == null || win == null) return;
        bool useNative = shellLayout != null && shellLayout.UsesNativeDwmBorder;
        frame.BorderThickness = (win.WindowState == WindowState.Maximized || useNative)
            ? new Thickness(0)
            : new Thickness(1);
    }

    double GetEffectiveWindowWidth()
    {
        if (shellLayout != null && shellLayout.IsApplyingBounds)
            return shellLayout.TargetWidth;
        return GetCurrentWindowWidth();
    }

    double ComputeWorkspaceRightDockTotalWidth()
    {
        double railW = (CanDockExpandedSidebar() && !sidebarCollapsed) ? 196.0 : 48.0;
        double rimR = (shellLayout != null && shellLayout.UsesNativeDwmBorder) ? 0.0 : 1.0;
        double w = GetEffectiveWindowWidth();
        bool showAi = aiDockVisibleInWorkspace && w >= 920.0;
        if (!showAi)
            return railW + rimR;
        return ComputeLockedAiDockColumnWidth() + railW + rimR;
    }

    double ComputeMaxWorkspaceAiDockWidth()
    {
        double w = GetEffectiveWindowWidth();
        double rimLR = (shellLayout != null && shellLayout.UsesNativeDwmBorder) ? 0.0 : 2.0;
        double railW = (CanDockExpandedSidebar() && !sidebarCollapsed) ? 196.0 : 48.0;
        double availForAi = w - rimLR - railW - AiSplitterWidth - MinWorkspaceToolWidthWithAi;
        return Math.Max(SettingsStore.MinAiDockWidth, Math.Min(SettingsStore.MaxAiDockWidth, Math.Floor(availForAi)));
    }

    double ComputeLockedAiDockColumnWidth()
    {
        double maxAllowed = ComputeMaxWorkspaceAiDockWidth();
        double desired;
        if (customAiDockWidth >= SettingsStore.MinAiDockWidth - 0.5)
        {
            desired = customAiDockWidth;
        }
        else
        {
            double compactW = shellLayout != null ? shellLayout.CompactWidth : ShellLayoutController.DefaultCompactWidth;
            double rimLR = (shellLayout != null && shellLayout.UsesNativeDwmBorder) ? 0.0 : 2.0;
            // Match Compact AI card width pixel-for-pixel when AiDockWidth == 0:
            // Compact card W = compactW - rimLR - 48 (rail) - 6 (margins 4+2) = compactW - rimLR - 54
            // Workspace card W = dockColW - 2 (margins 0+2, splitter sits in Col 1) => dockColW = compactW - rimLR - 52
            desired = Math.Round(compactW - rimLR - 52.0);
        }
        return Math.Max(SettingsStore.MinAiDockWidth, Math.Min(maxAllowed, Math.Round(desired)));
    }

    public bool IsAiPanelWide()
    {
        if (IsCompactMode)
        {
            double curW = GetCurrentWindowWidth();
            if (shellLayout != null && shellLayout.IsApplyingBounds)
                curW = shellLayout.TargetWidth;
            return curW >= ShellLayoutController.CompactWideThreshold;
        }

        if (!aiDockVisibleInWorkspace)
            return false;

        var aiCol = Get<ColumnDefinition>("AiDockCol");
        double dockW = (aiCol != null && aiCol.ActualWidth > 1.0)
            ? aiCol.ActualWidth
            : ComputeLockedAiDockColumnWidth();
        return dockW >= AiDockWideThreshold;
    }

    public void ToggleAiPanelWide()
    {
        if (IsCompactMode)
        {
            if (shellLayout != null)
                shellLayout.ToggleCompactWideWidth(true);
            NotifyAiPanelWideChangedIfNeeded();
            return;
        }

        double w = GetEffectiveWindowWidth();
        if (w < 920.0)
        {
            UiFeedback.ToastInfo(
                IsMirroredLayout ? "当前窗口较窄，拉宽窗口后可调整左侧 AI 面板宽度" : "当前窗口较窄，拉宽窗口后可调整右侧 AI 面板宽度",
                win);
            return;
        }

        if (!aiDockVisibleInWorkspace)
        {
            userToggledAiDockInWorkspace = true;
            aiDockVisibleInWorkspace = true;
        }

        bool currentlyWide = IsAiPanelWide();
        double maxAllowed = ComputeMaxWorkspaceAiDockWidth();
        double targetDockW = currentlyWide
            ? AiDockStandardToggleWidth
            : Math.Min(AiDockWideToggleWidth, maxAllowed);
        targetDockW = Math.Max(SettingsStore.MinAiDockWidth, Math.Min(maxAllowed, Math.Round(targetDockW)));

        customAiDockWidth = targetDockW;
        PersistCustomAiDockWidth(targetDockW);
        ApplyWorkspaceDrawerColumns();
        UpdateResponsiveChrome();
        RefreshNavVisualStates();
        NotifyAiPanelWideChangedIfNeeded();
    }

    void PersistCustomAiDockWidth(double width)
    {
        if (settings == null || settings.HasLoadError || settings.MigrationFailed || settings.IsUsingFallbackDefaults)
            return;
        try { settings.ApplyAiDockWidth(width, true); }
        catch { }
    }

    void NotifyAiPanelWideChangedIfNeeded()
    {
        bool wide = IsAiPanelWide();
        if (lastReportedAiPanelWide.HasValue && lastReportedAiPanelWide.Value == wide)
            return;
        lastReportedAiPanelWide = wide;
        Action<bool> handler = AiPanelWideChanged;
        if (handler != null)
        {
            try { handler(wide); }
            catch { }
        }
    }

    void WireAiDockSplitter()
    {
        var splitter = Get<GridSplitter>("AiDockSplitter");
        if (splitter == null) return;

        splitter.DragStarted += delegate
        {
            isDraggingAiSplitter = true;
        };

        splitter.DragDelta += delegate
        {
            if (IsCompactMode) return;
            var aiCol = Get<ColumnDefinition>("AiDockCol");
            if (aiCol == null) return;
            double maxAllowed = ComputeMaxWorkspaceAiDockWidth();
            double actual = aiCol.Width.IsAbsolute
                ? aiCol.Width.Value
                : (aiCol.ActualWidth > 1.0 ? aiCol.ActualWidth : aiCol.Width.Value);
            double clamped = Math.Max(SettingsStore.MinAiDockWidth, Math.Min(maxAllowed, Math.Round(actual)));
            customAiDockWidth = clamped;
            if (Math.Abs(actual - clamped) > 0.5)
                aiCol.Width = new GridLength(clamped, GridUnitType.Pixel);
            NotifyAiPanelWideChangedIfNeeded();
        };

        splitter.DragCompleted += delegate
        {
            isDraggingAiSplitter = false;
            if (IsCompactMode) return;
            var aiCol = Get<ColumnDefinition>("AiDockCol");
            if (aiCol == null) return;
            double maxAllowed = ComputeMaxWorkspaceAiDockWidth();
            double actual = aiCol.Width.IsAbsolute
                ? aiCol.Width.Value
                : (aiCol.ActualWidth > 1.0 ? aiCol.ActualWidth : aiCol.Width.Value);
            double clamped = Math.Max(SettingsStore.MinAiDockWidth, Math.Min(maxAllowed, Math.Round(actual)));
            aiCol.Width = new GridLength(clamped, GridUnitType.Pixel);
            customAiDockWidth = clamped;
            PersistCustomAiDockWidth(clamped);
            NotifyAiPanelWideChangedIfNeeded();
        };

        splitter.MouseDoubleClick += delegate
        {
            if (IsCompactMode) return;
            customAiDockWidth = 0.0;
            PersistCustomAiDockWidth(0.0);
            ApplyWorkspaceDrawerColumns();
            NotifyAiPanelWideChangedIfNeeded();
            UiFeedback.ToastInfo("已恢复 AI 面板默认宽度", win);
        };
    }

    void WireCompactResizeGrip()
    {
        var grip = Get<Border>("CompactResizeGrip");
        var pill = Get<Border>("CompactResizeGripPill");
        if (grip == null) return;

        grip.MouseEnter += delegate
        {
            if (!IsCompactMode) return;
            if (pill != null)
            {
                pill.Opacity = 0.72;
                pill.Height = 52;
            }
        };
        grip.MouseLeave += delegate
        {
            if (pill != null)
            {
                pill.Opacity = 0.0;
                pill.Height = 36;
            }
        };
        grip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
        {
            if (!IsCompactMode) return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                if (shellLayout != null)
                    shellLayout.SetCompactWidth(ShellLayoutController.DefaultCompactWidth, true);
                UiFeedback.ToastInfo("已恢复 AI 窄窗默认宽度", win);
                return;
            }
            if (win == null) return;
            IntPtr hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;
            if (pill != null)
            {
                pill.Opacity = 1.0;
                pill.Height = 68;
            }
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(IsMirroredLayout ? HTRIGHT : HTLEFT), IntPtr.Zero);
            }
            catch { }
            finally
            {
                if (pill != null)
                {
                    pill.Opacity = grip.IsMouseOver ? 0.72 : 0.0;
                    pill.Height = grip.IsMouseOver ? 52 : 36;
                }
            }
        };
    }

    public void ToggleMirroredLayout(bool animate = true)
    {
        SetDockSide(IsMirroredLayout ? ShellDockSide.Right : ShellDockSide.Left, animate);
    }

    public void SetDockSide(ShellDockSide targetSide, bool animate = true)
    {
        CloseSidebarOverlay();
        try { CloseAiPopovers(false); } catch { }
        if (shellLayout != null)
        {
            shellLayout.SetDockSide(targetSide, animate);
        }
        else
        {
            if (settings != null && !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults)
                settings.ApplyLayoutDockSide(ShellLayoutController.FormatDockSide(targetSide), true);
            ApplyMirroredLayoutVisuals(targetSide);
            UpdateResponsiveChrome();
            RefreshNavVisualStates();
        }
    }

    void OnShellDockSideChanged(ShellDockSide side)
    {
        bool useWorkspaceMotion = !IsCompactMode
            && shellLayout != null
            && !shellLayout.IsApplyingBounds
            && shellLayout.LastDockSideSwitchAnimated
            && win != null
            && win.IsVisible
            && !UiMotion.IsReducedMotion;

        if (useWorkspaceMotion)
        {
            int seq = ++mirrorLayoutAnimSeq;
            isMirroredLayoutAnimating = true;
            UiMotion.RunMirroredLayoutTransition(
                Get<Grid>("MainShellGrid"),
                Get<Border>("Sidebar"),
                Get<Border>("AiDockFrame"),
                Get<Border>("WorkspaceDrawerFrame"),
                Get<GridSplitter>("AiDockSplitter"),
                side == ShellDockSide.Left,
                true,
                delegate
                {
                    ApplyMirroredLayoutVisuals(side);
                },
                delegate
                {
                    if (seq != mirrorLayoutAnimSeq) return;
                    isMirroredLayoutAnimating = false;
                    UpdateResponsiveChrome();
                    RefreshNavVisualStates();
                    NotifyAiPanelWideChangedIfNeeded();
                });
        }
        else
        {
            mirrorLayoutAnimSeq++;
            isMirroredLayoutAnimating = false;
            ApplyMirroredLayoutVisuals(side);
            if (shellLayout == null || !shellLayout.IsTransitioning || shellLayout.IsApplyingBounds)
            {
                UpdateResponsiveChrome();
                RefreshNavVisualStates();
                NotifyAiPanelWideChangedIfNeeded();
            }
        }
    }

    void OnShellDockSideTransitionCompleted(ShellDockSide side)
    {
        if (isMirroredLayoutAnimating)
            return;
        ApplyMirroredLayoutVisuals(side);
        UpdateResponsiveChrome();
        RefreshNavVisualStates();
        NotifyAiPanelWideChangedIfNeeded();
    }

    void ApplyMirroredLayoutVisuals(ShellDockSide side)
    {
        bool mirrored = (side == ShellDockSide.Left);

        var mainGrid = Get<Grid>("MainShellGrid");
        var drawerCol = Get<ColumnDefinition>("WorkspaceDrawerCol");
        var splitterCol = Get<ColumnDefinition>("AiSplitterCol");
        var aiCol = Get<ColumnDefinition>("AiDockCol");
        var sidebarCol = Get<ColumnDefinition>("SidebarCol");

        var drawerFrame = Get<Border>("WorkspaceDrawerFrame");
        var splitter = Get<GridSplitter>("AiDockSplitter");
        var aiDockFrame = Get<Border>("AiDockFrame");
        var sidebar = Get<Border>("Sidebar");
        var overlayHost = Get<Grid>("SidebarOverlayHost");
        var overlayCard = Get<Border>("SidebarOverlayCard");

        if (mainGrid != null && drawerCol != null && splitterCol != null && aiCol != null && sidebarCol != null)
        {
            ColumnDefinition c0 = mirrored ? sidebarCol : drawerCol;
            ColumnDefinition c1 = mirrored ? aiCol : splitterCol;
            ColumnDefinition c2 = mirrored ? splitterCol : aiCol;
            ColumnDefinition c3 = mirrored ? drawerCol : sidebarCol;

            bool orderMatches = mainGrid.ColumnDefinitions.Count == 4
                && ReferenceEquals(mainGrid.ColumnDefinitions[0], c0)
                && ReferenceEquals(mainGrid.ColumnDefinitions[1], c1)
                && ReferenceEquals(mainGrid.ColumnDefinitions[2], c2)
                && ReferenceEquals(mainGrid.ColumnDefinitions[3], c3);

            if (!orderMatches)
            {
                mainGrid.ColumnDefinitions.Clear();
                mainGrid.ColumnDefinitions.Add(c0);
                mainGrid.ColumnDefinitions.Add(c1);
                mainGrid.ColumnDefinitions.Add(c2);
                mainGrid.ColumnDefinitions.Add(c3);
            }
        }

        if (mirrored)
        {
            if (sidebar != null) Grid.SetColumn(sidebar, 0);
            if (aiDockFrame != null) Grid.SetColumn(aiDockFrame, 1);
            if (splitter != null) Grid.SetColumn(splitter, 2);
            if (drawerFrame != null) Grid.SetColumn(drawerFrame, 3);
            if (overlayHost != null)
            {
                Grid.SetColumn(overlayHost, 1);
                Grid.SetColumnSpan(overlayHost, 3);
            }
            if (overlayCard != null) overlayCard.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            if (drawerFrame != null) Grid.SetColumn(drawerFrame, 0);
            if (splitter != null) Grid.SetColumn(splitter, 1);
            if (aiDockFrame != null) Grid.SetColumn(aiDockFrame, 2);
            if (sidebar != null) Grid.SetColumn(sidebar, 3);
            if (overlayHost != null)
            {
                Grid.SetColumn(overlayHost, 0);
                Grid.SetColumnSpan(overlayHost, 3);
            }
            if (overlayCard != null) overlayCard.HorizontalAlignment = HorizontalAlignment.Right;
        }

        ApplyWorkspaceDrawerColumns(mirrored);
        SyncCompactResizeGripVisual(mirrored);
        SyncRailDirectionalAffordances(mirrored);
        UpdateLayoutDirectionChrome(mirrored);
        SyncToastHostMargin(mirrored);
    }

    void SyncCompactResizeGripVisual(bool mirrored)
    {
        var grip = Get<Border>("CompactResizeGrip");
        if (grip == null) return;
        grip.Visibility = IsCompactMode ? Visibility.Visible : Visibility.Collapsed;
        grip.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        grip.ToolTip = mirrored
            ? "向右拖拽自由加宽 AI 窄窗（双击恢复默认宽度）"
            : "向左拖拽自由加宽 AI 窄窗（双击恢复默认宽度）";
    }

    void SyncRailDirectionalAffordances(bool mirrored)
    {
        PlacementMode tipPlace = mirrored ? PlacementMode.Right : PlacementMode.Left;
        double tipOffset = mirrored ? 6.0 : -6.0;
        HorizontalAlignment barAlign = mirrored ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Thickness barMargin = mirrored ? new Thickness(2, 0, 0, 0) : new Thickness(0, 0, 2, 0);

        if (homeNavItem != null)
        {
            if (homeNavItem.RootBorder != null)
            {
                ToolTipService.SetPlacement(homeNavItem.RootBorder, tipPlace);
                ToolTipService.SetHorizontalOffset(homeNavItem.RootBorder, tipOffset);
            }
            if (homeNavItem.ActiveEdgeBar != null)
            {
                homeNavItem.ActiveEdgeBar.HorizontalAlignment = barAlign;
                homeNavItem.ActiveEdgeBar.Margin = barMargin;
            }
        }

        for (int i = 0; i < navItems.Count; i++)
        {
            var item = navItems[i];
            if (item == null) continue;
            if (item.RootBorder != null)
            {
                ToolTipService.SetPlacement(item.RootBorder, tipPlace);
                ToolTipService.SetHorizontalOffset(item.RootBorder, tipOffset);
            }
            if (item.ActiveEdgeBar != null)
            {
                item.ActiveEdgeBar.HorizontalAlignment = barAlign;
                item.ActiveEdgeBar.Margin = barMargin;
            }
        }

        string[] footerBtnNames = new string[] { "NavMirrorLayoutBtn", "NavThemeBtn", "NavHelpBtn", "NavSettingsBtn" };
        for (int i = 0; i < footerBtnNames.Length; i++)
        {
            var fb = Get<Button>(footerBtnNames[i]);
            if (fb != null)
            {
                ToolTipService.SetPlacement(fb, tipPlace);
                ToolTipService.SetHorizontalOffset(fb, tipOffset);
            }
        }

        var helpBar = Get<Border>("NavHelpActiveBar");
        if (helpBar != null)
        {
            helpBar.HorizontalAlignment = barAlign;
            helpBar.Margin = barMargin;
        }
    }

    void UpdateLayoutDirectionChrome(bool mirrored)
    {
        string collapseIcon = mirrored ? "IconGeoDrawerCollapseLeft" : "IconGeoDrawerCollapse";
        string collapseTip = mirrored ? "收起右侧工具抽屉，返回纯 AI 窄窗" : "收起左侧工具抽屉，返回纯 AI 窄窗";
        SetButtonIcon("DrawerCollapseBtn", collapseIcon, 15, collapseTip, "Ctrl+1", "IconDefaultBrush");

        string mirrorIconKey = mirrored ? "IconGeoDockRight" : "IconGeoDockLeft";
        string mirrorTitle = mirrored ? "切换右侧默认布局" : "切换左侧镜像布局";
        string mirrorDesc = mirrored
            ? "恢复导航栏与 AI 栏在右侧，工作区向左展开"
            : "将导航栏与 AI 栏镜像至左侧，工作区向右展开";

        SetSlotStrokeIcon("NavMirrorLayoutIconSlot", mirrorIconKey, 18, "IconDefaultBrush");
        SetSlotStrokeIcon("OverlayMirrorLayoutIconSlot", mirrorIconKey, 16, "IconDefaultBrush");

        var mirrorBtn = Get<Button>("NavMirrorLayoutBtn");
        if (mirrorBtn != null)
        {
            mirrorBtn.ToolTip = UiFeedback.BuildShortcutTooltip(mirrorTitle, null, mirrorDesc);
            AutomationProperties.SetName(mirrorBtn, mirrorTitle);
        }
        var navMirrorLbl = Get<TextBlock>("NavMirrorLayoutLabel");
        if (navMirrorLbl != null) navMirrorLbl.Text = mirrored ? "右侧默认" : "左侧镜像";

        var overlayMirrorLbl = Get<TextBlock>("OverlayMirrorLayoutLabel");
        if (overlayMirrorLbl != null) overlayMirrorLbl.Text = mirrorTitle;
    }

    void SyncToastHostMargin(bool mirrored)
    {
        if (win == null) return;
        double railPad = isSidebarVisuallyExpanded ? 204.0 : 56.0;
        double outerPad = IsCompactMode ? 12.0 : 16.0;
        if (mirrored)
            UiFeedback.SetToastHostMargin(win, new Thickness(railPad, 48, outerPad, 16));
        else
            UiFeedback.SetToastHostMargin(win, new Thickness(outerPad, 48, railPad, 16));
    }

    void OnShellModeChanged(ShellWindowMode mode)
    {
        SyncShellChromeForMode(mode, false);
        NotifyAiPanelWideChangedIfNeeded();
    }

    void OnShellTransitionCompleted(ShellWindowMode mode)
    {
        UpdateResponsiveChrome();
        NotifyAiPanelWideChangedIfNeeded();
        if (mode == ShellWindowMode.Workspace)
        {
            var drawerFrame = Get<Border>("WorkspaceDrawerFrame");
            var topBarArea = Get<Grid>("WorkspaceTopBarArea");
            if (drawerFrame != null)
            {
                drawerFrame.BeginAnimation(UIElement.OpacityProperty, null);
                drawerFrame.Opacity = 1.0;
            }
            if (topBarArea != null)
            {
                topBarArea.BeginAnimation(UIElement.OpacityProperty, null);
                topBarArea.Opacity = 1.0;
            }
        }
        else if (mode == ShellWindowMode.Compact && !IsNarrowHelpOpen)
        {
            try { FocusAiInput(); } catch { }
        }
    }

    void ApplyWorkspaceDrawerColumns()
    {
        ApplyWorkspaceDrawerColumns(IsMirroredLayout);
    }

    void ApplyWorkspaceDrawerColumns(bool mirrored)
    {
        if (isDraggingAiSplitter) return;

        var drawerCol = Get<ColumnDefinition>("WorkspaceDrawerCol");
        var splitterCol = Get<ColumnDefinition>("AiSplitterCol");
        var aiCol = Get<ColumnDefinition>("AiDockCol");
        var drawerFrame = Get<Border>("WorkspaceDrawerFrame");
        var splitter = Get<GridSplitter>("AiDockSplitter");
        var aiDockFrame = Get<Border>("AiDockFrame");

        SyncCompactResizeGripVisual(mirrored);

        if (IsCompactMode)
        {
            if (drawerCol != null)
            {
                drawerCol.MinWidth = 0.0;
                drawerCol.Width = new GridLength(0.0, GridUnitType.Pixel);
            }
            if (splitterCol != null) splitterCol.Width = new GridLength(0.0, GridUnitType.Pixel);
            if (splitter != null) splitter.Visibility = Visibility.Collapsed;
            if (aiCol != null)
            {
                aiCol.MinWidth = 0.0;
                aiCol.MaxWidth = double.PositiveInfinity;
                aiCol.Width = new GridLength(1.0, GridUnitType.Star);
            }
            if (drawerFrame != null)
            {
                drawerFrame.BeginAnimation(UIElement.OpacityProperty, null);
                drawerFrame.Opacity = 1.0;
                drawerFrame.Visibility = Visibility.Collapsed;
            }
            if (aiDockFrame != null)
            {
                aiDockFrame.Visibility = Visibility.Visible;
                aiDockFrame.Margin = mirrored ? new Thickness(2, 0, 4, 4) : new Thickness(4, 0, 2, 4);
            }
            Show("AiCompactHost", true);
            return;
        }

        // Workspace mode: sleek 4px outer / 6px draggable splitter gap rounded tool card & resizable AI card (mirrored cleanly when Left-docked!)
        double w = GetEffectiveWindowWidth();
        if (!userToggledAiDockInWorkspace)
            aiDockVisibleInWorkspace = (w >= AiDockAutoHideBreakpoint);

        bool showAiDock = aiDockVisibleInWorkspace && w >= 920.0;
        if (drawerFrame != null)
        {
            drawerFrame.BeginAnimation(UIElement.OpacityProperty, null);
            drawerFrame.Opacity = 1.0;
            drawerFrame.Visibility = Visibility.Visible;
        }

        if (showAiDock)
        {
            double maxAiW = ComputeMaxWorkspaceAiDockWidth();
            double dockW = ComputeLockedAiDockColumnWidth();
            if (drawerCol != null)
            {
                drawerCol.MinWidth = Math.Min(MinWorkspaceToolWidthWithAi, Math.Max(300.0, w - dockW - 60.0));
                drawerCol.Width = new GridLength(1.0, GridUnitType.Star);
            }
            if (splitterCol != null) splitterCol.Width = new GridLength(AiSplitterWidth, GridUnitType.Pixel);
            if (splitter != null) splitter.Visibility = Visibility.Visible;
            if (aiCol != null)
            {
                aiCol.MinWidth = SettingsStore.MinAiDockWidth;
                aiCol.MaxWidth = maxAiW;
                aiCol.Width = new GridLength(dockW, GridUnitType.Pixel);
            }
            if (drawerFrame != null)
                drawerFrame.Margin = mirrored ? new Thickness(0, 0, 4, 4) : new Thickness(4, 0, 0, 4);
            if (aiDockFrame != null)
            {
                aiDockFrame.Visibility = Visibility.Visible;
                aiDockFrame.Margin = mirrored ? new Thickness(2, 0, 0, 4) : new Thickness(0, 0, 2, 4);
            }
            Show("AiCompactHost", true);
        }
        else
        {
            if (drawerCol != null)
            {
                drawerCol.MinWidth = 0.0;
                drawerCol.Width = new GridLength(1.0, GridUnitType.Star);
            }
            if (splitterCol != null) splitterCol.Width = new GridLength(0.0, GridUnitType.Pixel);
            if (splitter != null) splitter.Visibility = Visibility.Collapsed;
            if (drawerFrame != null)
                drawerFrame.Margin = mirrored ? new Thickness(2, 0, 4, 4) : new Thickness(4, 0, 2, 4);
            if (aiCol != null)
            {
                aiCol.MinWidth = 0.0;
                aiCol.MaxWidth = double.PositiveInfinity;
                aiCol.Width = new GridLength(0.0, GridUnitType.Pixel);
            }
            if (aiDockFrame != null)
            {
                aiDockFrame.Visibility = Visibility.Collapsed;
            }
        }
    }

    public void ToggleAiDockInWorkspace()
    {
        if (IsCompactMode) return;
        userToggledAiDockInWorkspace = true;
        aiDockVisibleInWorkspace = !aiDockVisibleInWorkspace;
        ApplyWorkspaceDrawerColumns();
        UpdateResponsiveChrome();
        RefreshNavVisualStates();
        if (aiDockVisibleInWorkspace)
        {
            try { FocusAiInput(); } catch { }
        }
    }

    void SyncShellChromeForMode(ShellWindowMode mode, bool animateSidebar)
    {
        bool compact = (mode == ShellWindowMode.Compact);

        // Unified 42 DIP topbar height across both modes (eliminates 2px vertical shift on AI panel!)
        var titleRow = Get<RowDefinition>("TitleBarRow");
        if (titleRow != null)
            titleRow.Height = new GridLength(42.0);

        Show("CompactTitleDragSpacer", compact);
        Show("WorkspaceTopBarArea", !compact);
        Show("WorkspaceTopRightTools", !compact);
        Show("Max", !compact);

        if (compact)
        {
            Show("AppBrandTitle", true);
            userToggledAiDockInWorkspace = false;
            aiDockVisibleInWorkspace = true;
        }
        else
        {
            CloseNarrowHelpOverlay();
        }

        ApplyWorkspaceDrawerColumns();
        ApplySidebarLayout(animateSidebar);
        UpdateResponsiveChrome();
        RefreshNavVisualStates();
        UpdateWindowTitle();
    }

    void OnSettingsStoreChanged(SettingsStore store, string category)
    {
        if (win == null || win.Dispatcher.HasShutdownStarted) return;
        win.Dispatcher.BeginInvoke(new Action(delegate
        {
            UiMotion.UserReducedMotion = settings.ReduceMotion;
            if (string.Equals(category, "appearance", StringComparison.OrdinalIgnoreCase))
            {
                bool effectiveDark = settings.ResolveEffectiveDarkTheme();
                if (UiTheme.IsDark != effectiveDark)
                    UiTheme.ApplyTheme(effectiveDark);
            }
            else if (string.Equals(category, "layout", StringComparison.OrdinalIgnoreCase))
            {
                ShellDockSide desired = settings.GetShellDockSide();
                if (shellLayout != null)
                {
                    if (shellLayout.DockSide != desired)
                        shellLayout.SetDockSide(desired, true);
                }
                else
                {
                    ApplyMirroredLayoutVisuals(desired);
                }
            }
            else if (string.Equals(category, "important", StringComparison.OrdinalIgnoreCase))
            {
                string effRoot = settings.GetEffectiveOutputRoot();
                if (!string.IsNullOrWhiteSpace(effRoot))
                    root = effRoot;
                RefreshComposerEngineBadge();
            }
            else if (string.Equals(category, "recent", StringComparison.OrdinalIgnoreCase))
            {
                RebuildHomeRecentTasks();
            }
        }));
    }

    void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        bool anyToolBusy = pluginManager != null && pluginManager.IsAnyBusy;
        bool aiBusy = (aiOrchestrator != null && aiOrchestrator.IsBusy) || IsAiTurnActive;
        if (!anyToolBusy && !aiBusy) return;

        if (settings == null || settings.ConfirmOnCloseBusy)
        {
            bool confirmStop = UiFeedback.Confirm(
                win,
                "任务正在执行中",
                "当前仍有任务正在处理。关闭窗口将中断未完成的导出或校验任务，确定要停止并关闭吗？",
                "停止并关闭",
                "继续运行",
                true);
            if (!confirmStop)
            {
                e.Cancel = true;
                return;
            }
        }
        if (pluginManager != null) pluginManager.StopAll();
        try { CancelActiveAiTurn(); } catch { }
    }

    // ==================== Keyboard Shortcuts ====================

    void OnShellPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (IsOverlayVisible("CommandPaletteOverlay"))
            {
                CloseCommandPalette();
                e.Handled = true;
                return;
            }
            if (IsOverlayVisible("EnvCheckOverlay"))
            {
                CloseEnvCheckOverlay();
                e.Handled = true;
                return;
            }
            if (IsOverlayVisible("SidebarOverlayHost"))
            {
                CloseSidebarOverlay();
                e.Handled = true;
                return;
            }
            if (IsOverlayVisible("NarrowHelpHost"))
            {
                CloseNarrowHelpOverlay();
                e.Handled = true;
                return;
            }
            if (IsCompactMode)
            {
                if (HandleAiEscapeKey())
                {
                    e.Handled = true;
                    return;
                }
            }
            // In Workspace mode with no shell overlays open, let active tool handle Esc (e.g. exit edit tool / zoom)
            return;
        }

        if (e.Key == Key.F1 && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (!e.IsRepeat) OpenContextualHelp();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Control) return;

        if (e.Key == Key.K)
        {
            if (!e.IsRepeat) ToggleCommandPalette();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.B)
        {
            if (!e.IsRepeat) ToggleSidebarManual();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.T)
        {
            if (!e.IsRepeat)
            {
                if (IsCompactMode)
                {
                    ShowNewTabMenu();
                }
                else
                {
                    var active = tabSplitHost != null ? tabSplitHost.ActiveTab : null;
                    if (active != null && pluginManager != null && pluginManager.Get(active.PluginKey) != null)
                        CreateNewTask(active.PluginKey, null);
                    else
                        ShowNewTabMenu();
                }
            }
            e.Handled = true;
            return;
        }
        if (e.Key == Key.W)
        {
            if (!e.IsRepeat && !IsCompactMode && tabSplitHost != null && tabSplitHost.ActiveTab != null && tabSplitHost.ActiveTab.Closable)
                tabSplitHost.CloseTab(tabSplitHost.ActiveTab.Id, false);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.OemComma) // Ctrl+,
        {
            if (!e.IsRepeat) OpenSettings(null, null);
            e.Handled = true;
            return;
        }
        if (e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            int idx = (int)e.Key - (int)Key.D1;
            if (idx == 0)
            {
                SelectPage("home");
                e.Handled = true;
            }
            else if (pluginManager != null)
            {
                string targetKey = ResolveToolKeyForCtrlDigit(idx + 1);
                if (!string.IsNullOrEmpty(targetKey))
                {
                    OpenOrFocusTool(targetKey);
                    e.Handled = true;
                }
            }
        }
    }

    string ResolveToolKeyForCtrlDigit(int digit)
    {
        if (pluginManager == null || digit < 2 || digit > 9) return null;
        string expected = "CTRL+" + digit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var plugins = pluginManager.Plugins;
        for (int i = 0; i < plugins.Count; i++)
        {
            var d = plugins[i] != null ? plugins[i].Descriptor : null;
            if (d == null || string.IsNullOrWhiteSpace(d.Shortcut)) continue;
            string norm = d.Shortcut.Trim().ToUpperInvariant().Replace(" ", "").Replace("CONTROL+", "CTRL+");
            if (string.Equals(norm, expected, StringComparison.OrdinalIgnoreCase))
                return d.Key;
        }
        int fallbackIdx = digit - 2;
        if (fallbackIdx >= 0 && fallbackIdx < plugins.Count && plugins[fallbackIdx] != null && plugins[fallbackIdx].Descriptor != null)
            return plugins[fallbackIdx].Descriptor.Key;
        return null;
    }

    // ==================== Drag & Drop Routing ====================

    bool IsPointInsideElement(DependencyObject src, FrameworkElement target)
    {
        if (src == null || target == null) return false;
        DependencyObject cur = src;
        while (cur != null)
        {
            if (ReferenceEquals(cur, target)) return true;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return false;
    }

    void OnShellPreviewDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (IsCompactMode)
        {
            return; // Handled exclusively by unified AI view inside AiCompactHost
        }
        var aiFrame = Get<Border>("AiDockFrame");
        if (aiFrame != null && aiFrame.Visibility == Visibility.Visible
            && IsPointInsideElement(e.OriginalSource as DependencyObject, aiFrame))
        {
            return; // Drop over right-docked AI pane stays routed exclusively to AI view!
        }
        var active = tabSplitHost != null ? tabSplitHost.ActiveTab : null;
        if (active == null) return;
        var session = active.Tag as IToolTaskSession;
        if (session != null)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && session.CanAcceptFiles(files))
                e.Effects = DragDropEffects.Copy;
        }
    }

    void OnShellPreviewDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (IsCompactMode)
        {
            return; // Handled exclusively by unified AI view inside AiCompactHost
        }
        var aiFrame = Get<Border>("AiDockFrame");
        if (aiFrame != null && aiFrame.Visibility == Visibility.Visible
            && IsPointInsideElement(e.OriginalSource as DependencyObject, aiFrame))
        {
            return; // Drop over right-docked AI pane stays routed exclusively to AI view!
        }
        var active = tabSplitHost != null ? tabSplitHost.ActiveTab : null;
        if (active == null) return;
        // Built-in art & proof handle drop directly on their own pane views (no double import)
        if (string.Equals(active.PluginKey, "art", StringComparison.OrdinalIgnoreCase)
            || string.Equals(active.PluginKey, "proof", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        var session = active.Tag as IToolTaskSession;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (session != null && files != null && files.Length > 0 && session.CanAcceptFiles(files))
        {
            e.Handled = true;
            try { session.AcceptFiles(files); }
            catch (Exception ex) { UiFeedback.ToastError("导入文件失败：" + ex.Message, win); }
        }
    }

    // ==================== Right-Edge Navigation Rail & Ctrl+B Temporary Overlay ====================

    bool CanDockExpandedSidebar()
    {
        if (IsCompactMode) return false;
        double w = GetEffectiveWindowWidth();
        if (w < 1100.0) return false;
        return true;
    }

    public void ToggleSidebar()
    {
        ToggleSidebarManual();
    }

    public void ToggleSidebarManual()
    {
        // Compact mode OR Workspace < 1100 / Split -> temporary floating overlay inside window;
        // NEVER expands window width and NEVER mutates settings.SidebarCollapsed!
        if (!CanDockExpandedSidebar())
        {
            if (IsSidebarOverlayOpen) CloseSidebarOverlay();
            else OpenSidebarOverlay();
            return;
        }

        CloseSidebarOverlay();
        sidebarCollapsed = !sidebarCollapsed;
        if (settings != null && !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults)
        {
            settings.SidebarCollapsed = sidebarCollapsed;
            try { settings.Save(); } catch { }
        }
        ApplySidebarLayout(true);
    }

    public void SetSidebarCollapsed(bool collapsed)
    {
        sidebarCollapsed = collapsed;
        ApplySidebarLayout(false);
    }

    void ApplySidebarLayout(bool animate)
    {
        bool effectiveExpanded = CanDockExpandedSidebar() && !sidebarCollapsed;
        isSidebarVisuallyExpanded = effectiveExpanded;

        var col = Get<ColumnDefinition>("SidebarCol");
        double targetW = effectiveExpanded ? 196.0 : 48.0;
        if (col != null)
        {
            if (animate)
                UiMotion.AnimateColumnWidth(col, targetW, UiMotion.PanelCollapseMs);
            else
                col.Width = new GridLength(targetW, GridUnitType.Pixel);
        }

        var filterWrap = Get<Grid>("PluginFilterWrap");
        if (filterWrap != null)
            filterWrap.Visibility = effectiveExpanded && pluginManager != null && pluginManager.Plugins.Count >= 8 ? Visibility.Visible : Visibility.Collapsed;

        ApplyFooterButtonLayout("NavMirrorLayoutBtn", "NavMirrorLayoutLabel", effectiveExpanded, 6);
        ApplyFooterButtonLayout("NavThemeBtn", "NavThemeLabel", effectiveExpanded, 6);
        ApplyFooterButtonLayout("NavHelpBtn", "NavHelpLabel", effectiveExpanded, 0);
        ApplyFooterButtonLayout("NavSettingsBtn", "NavSettingsLabel", effectiveExpanded, 0);

        if (homeNavItem != null) ApplyNavItemLayout(homeNavItem, effectiveExpanded);
        for (int i = 0; i < navItems.Count; i++)
            ApplyNavItemLayout(navItems[i], effectiveExpanded);

        var container = Get<StackPanel>("SidebarPlugins");
        if (container != null)
        {
            foreach (UIElement el in container.Children)
            {
                var hdr = el as TextBlock;
                if (hdr != null && object.Equals(hdr.Tag, "cat_header"))
                    hdr.Visibility = effectiveExpanded ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        SyncToastHostMargin(IsMirroredLayout);
        RefreshNavVisualStates();
    }

    void ApplyFooterButtonLayout(string btnName, string labelName, bool expanded, double bottomMargin)
    {
        var btn = Get<Button>(btnName);
        var lbl = Get<TextBlock>(labelName);
        if (lbl != null) lbl.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (btn != null)
        {
            btn.Width = expanded ? double.NaN : 36.0;
            btn.HorizontalAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            btn.HorizontalContentAlignment = expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            btn.Padding = expanded ? new Thickness(10, 0, 10, 0) : new Thickness(0);
            btn.Margin = expanded ? new Thickness(6, 0, 6, bottomMargin) : new Thickness(0, 0, 0, bottomMargin);
        }
    }

    void ApplyNavItemLayout(SidebarNavItem item, bool expanded)
    {
        if (item == null || item.RootBorder == null) return;
        item.RootBorder.Width = double.NaN;
        item.RootBorder.Height = 36.0;
        item.RootBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
        item.RootBorder.Padding = new Thickness(0);

        if (item.CirclePill != null)
        {
            item.CirclePill.Width = expanded ? double.NaN : 34.0;
            item.CirclePill.Height = expanded ? 36.0 : 34.0;
            item.CirclePill.CornerRadius = new CornerRadius(expanded ? 18.0 : 17.0);
            item.CirclePill.HorizontalAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            item.CirclePill.VerticalAlignment = VerticalAlignment.Center;
            item.CirclePill.Margin = expanded ? new Thickness(6, 0, 6, 0) : new Thickness(0);
            item.CirclePill.Padding = expanded ? new Thickness(10, 0, 8, 0) : new Thickness(0);
        }

        if (item.TextStack != null) item.TextStack.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (item.ShortcutText != null)
            item.ShortcutText.Visibility = expanded && !string.IsNullOrEmpty(item.Shortcut) && !(item.IsHovered && item.NewTaskBtn != null) ? Visibility.Visible : Visibility.Collapsed;
        if (item.NewTaskBtn != null)
            item.NewTaskBtn.Visibility = expanded && item.IsHovered ? Visibility.Visible : Visibility.Collapsed;
        if (item.RowGrid != null)
        {
            item.RowGrid.HorizontalAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            if (item.IconHost != null)
                item.IconHost.Margin = expanded ? new Thickness(0, 0, 10, 0) : new Thickness(0);
        }
    }

    void InitializeSidebarOverlay()
    {
        var backdrop = Get<Border>("SidebarOverlayBackdrop");
        if (backdrop != null) backdrop.MouseLeftButtonDown += delegate { CloseSidebarOverlay(); };
        Click("SidebarOverlayCloseBtn", CloseSidebarOverlay);
        Click("OverlayMirrorLayoutBtn", delegate
        {
            CloseSidebarOverlay();
            ToggleMirroredLayout(true);
        });
        Click("OverlayThemeBtn", delegate
        {
            CloseSidebarOverlay();
            ToggleTheme();
        });
        Click("OverlayHelpBtn", delegate
        {
            CloseSidebarOverlay();
            OpenContextualHelp();
        });
        Click("OverlaySettingsBtn", delegate
        {
            CloseSidebarOverlay();
            OpenSettings(null, null);
        });

        var box = Get<TextBox>("SidebarOverlayFilterBox");
        if (box != null)
        {
            box.TextChanged += delegate
            {
                overlayFilterQuery = box.Text ?? "";
                var hint = Get<TextBlock>("SidebarOverlayFilterHint");
                if (hint != null) hint.Visibility = string.IsNullOrEmpty(overlayFilterQuery) ? Visibility.Visible : Visibility.Collapsed;
                RebuildSidebarOverlayList();
            };
        }
    }

    public void OpenSidebarOverlay()
    {
        CloseCommandPalette();
        CloseEnvCheckOverlay();
        overlayFilterQuery = "";
        var box = Get<TextBox>("SidebarOverlayFilterBox");
        if (box != null) box.Text = "";
        RebuildSidebarOverlayList();
        UpdateResponsiveChrome();

        var host = Get<Grid>("SidebarOverlayHost");
        if (host != null)
        {
            host.Visibility = Visibility.Visible;
            UiMotion.FadeIn(host, UiMotion.MenuDropdownMs);
        }
        var card = Get<Border>("SidebarOverlayCard");
        if (card != null) UiMotion.SlideFadeIn(card, IsMirroredLayout ? -10 : 10, 0, UiMotion.PanelCollapseMs);

        if (box != null)
        {
            box.Focus();
            Keyboard.Focus(box);
        }
    }

    public void CloseSidebarOverlay()
    {
        if (!IsSidebarOverlayOpen) return;
        Show("SidebarOverlayHost", false);
        if (IsCompactMode && !IsNarrowHelpOpen)
        {
            try { FocusAiInput(); } catch { }
        }
    }

    void RebuildSidebarOverlayList()
    {
        var list = Get<StackPanel>("SidebarOverlayList");
        if (list == null) return;
        list.Children.Clear();

        string q = (overlayFilterQuery ?? "").Trim();

        // Always allow jumping back to AI at top of overlay
        if (string.IsNullOrEmpty(q) || FuzzyMatch("AI 助手 首页 home ai", q))
        {
            list.Children.Add(BuildOverlayNavRow("home", "AI 助手", "IconGeoAi", "Ctrl+1", false, delegate
            {
                CloseSidebarOverlay();
                SelectPage("home");
            }));
        }

        if (pluginManager == null) return;
        var filtered = pluginManager.Plugins
            .Where(p => string.IsNullOrEmpty(q) || p.Descriptor.MatchesQuery(q))
            .OrderBy(p => PluginCategory.SortOrder(p.Descriptor.Category))
            .ThenBy(p => p.Descriptor.Order)
            .ToList();

        string lastCat = null;
        for (int i = 0; i < filtered.Count; i++)
        {
            var d = filtered[i].Descriptor;
            if (!string.Equals(lastCat, d.Category, StringComparison.OrdinalIgnoreCase))
            {
                lastCat = d.Category;
                var hdr = new TextBlock
                {
                    Text = PluginCategory.DisplayName(d.Category),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(10, 10, 6, 4)
                };
                hdr.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                list.Children.Add(hdr);
            }
            string key = d.Key;
            list.Children.Add(BuildOverlayNavRow(key, d.Name, d.GetEffectiveIconGeoKey(), d.Shortcut, true, delegate
            {
                CloseSidebarOverlay();
                OpenOrFocusTool(key);
            }));
        }

        if (list.Children.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "没有匹配的工具",
                FontSize = 12.5,
                Margin = new Thickness(12, 16, 12, 16)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            list.Children.Add(empty);
        }
    }

    FrameworkElement BuildOverlayNavRow(string key, string name, string iconGeoKey, string shortcut, bool supportsNewTask, Action onClick)
    {
        bool active = string.Equals(current, key, StringComparison.OrdinalIgnoreCase);
        var rowBorder = new Border
        {
            Height = 36,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 0, 8, 0),
            Margin = new Thickness(0, 2, 0, 2),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent
        };
        if (active) rowBorder.SetResourceReference(Border.BackgroundProperty, "NavSelectedBg");
        AutomationProperties.SetName(rowBorder, name);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var ic = UiTheme.BuildStrokeIcon(iconGeoKey, 16, active ? "IconPrimaryBrush" : "IconDefaultBrush");
        ic.Margin = new Thickness(0, 0, 10, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(ic, 0);
        grid.Children.Add(ic);

        var lbl = new TextBlock
        {
            Text = name,
            FontSize = 13,
            FontWeight = active ? FontWeights.Medium : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(lbl, 1);
        grid.Children.Add(lbl);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrEmpty(shortcut))
        {
            var sc = new TextBlock
            {
                Text = shortcut,
                FontSize = 11,
                Margin = new Thickness(6, 0, supportsNewTask ? 4 : 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            sc.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            right.Children.Add(sc);
        }
        if (supportsNewTask)
        {
            var plusBtn = new Button
            {
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "新开独立「" + name + "」任务"
            };
            ApplyShellStyle(plusBtn, "IconButtonCompact");
            plusBtn.Width = 22;
            plusBtn.Height = 22;
            plusBtn.Content = UiTheme.BuildStrokeIcon("IconGeoPlus", 11.5, "IconDefaultBrush");
            plusBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                CloseSidebarOverlay();
                CreateNewTask(key, null);
            };
            right.Children.Add(plusBtn);
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        rowBorder.Child = grid;

        rowBorder.MouseEnter += delegate
        {
            if (!active) rowBorder.SetResourceReference(Border.BackgroundProperty, "HoverBg");
        };
        rowBorder.MouseLeave += delegate
        {
            if (!active) rowBorder.Background = Brushes.Transparent;
        };
        rowBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
        {
            if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject, rowBorder)) return;
            if (onClick != null) onClick();
        };

        return rowBorder;
    }

    void BuildPrimaryNavItems()
    {
        // Unified single AI entry (sparkle) — NavAiWrap completely removed in 7.0!
        var homeWrap = Get<Border>("NavHomeWrap");
        if (homeWrap != null)
        {
            homeNavItem = CreateNavItem("home", "AI 助手", null, "IconGeoAi", "Ctrl+1", null, false);
            homeWrap.Child = homeNavItem.RootBorder;
        }
    }

    void RebuildPluginSidebar()
    {
        var container = Get<StackPanel>("SidebarPlugins");
        if (container == null) return;
        container.Children.Clear();
        navItems.Clear();
        if (pluginManager == null) return;

        string query = (pluginFilterQuery ?? "").Trim();
        var filtered = pluginManager.Plugins
            .Where(p => string.IsNullOrEmpty(query) || p.Descriptor.MatchesQuery(query))
            .OrderBy(p => PluginCategory.SortOrder(p.Descriptor.Category))
            .ThenBy(p => p.Descriptor.Order)
            .ToList();

        string lastCat = null;
        for (int i = 0; i < filtered.Count; i++)
        {
            var p = filtered[i];
            var d = p.Descriptor;
            if (filtered.Count >= 6 && !string.Equals(lastCat, d.Category, StringComparison.OrdinalIgnoreCase))
            {
                lastCat = d.Category;
                var hdr = new TextBlock
                {
                    Text = PluginCategory.DisplayName(d.Category),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(16, i == 0 ? 2 : 10, 6, 4),
                    Tag = "cat_header",
                    Visibility = isSidebarVisuallyExpanded ? Visibility.Visible : Visibility.Collapsed
                };
                hdr.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                container.Children.Add(hdr);
            }
            var item = CreateNavItem(d.Key, d.Name, d.Category, d.GetEffectiveIconGeoKey(), d.Shortcut, p, true);
            navItems.Add(item);
            container.Children.Add(item.RootBorder);
        }

        ApplySidebarLayout(false);
    }

    SidebarNavItem CreateNavItem(string key, string name, string category, string iconGeoKey, string shortcut, IToolPlugin plugin, bool supportsNewTask)
    {
        var item = new SidebarNavItem
        {
            Key = key,
            Name = name,
            Category = category,
            IconGeoKey = string.IsNullOrEmpty(iconGeoKey) ? "IconGeoExt" : iconGeoKey,
            Shortcut = shortcut,
            Plugin = plugin
        };

        string tipDesc = supportsNewTask ? "左键回到最近任务 · 中键新开独立任务" : "返回 AI 首页与对话";
        bool mirrored = IsMirroredLayout;
        var rootBorder = new Border
        {
            Height = 36,
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = null,
            ToolTip = UiFeedback.BuildShortcutTooltip(name, shortcut, tipDesc)
        };
        ToolTipService.SetPlacement(rootBorder, mirrored ? PlacementMode.Right : PlacementMode.Left);
        ToolTipService.SetHorizontalOffset(rootBorder, mirrored ? 6.0 : -6.0);
        AutomationProperties.SetName(rootBorder, string.IsNullOrEmpty(shortcut) ? name : (name + " (" + shortcut + ")"));
        item.RootBorder = rootBorder;

        var activeEdgeBar = new Border
        {
            Width = 2.5,
            Height = 14,
            CornerRadius = new CornerRadius(1.25),
            HorizontalAlignment = mirrored ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = mirrored ? new Thickness(2, 0, 0, 0) : new Thickness(0, 0, 2, 0),
            Opacity = 0.85,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true
        };
        activeEdgeBar.SetResourceReference(Border.BackgroundProperty, "IconPrimaryBrush");
        item.ActiveEdgeBar = activeEdgeBar;

        // 34px circular selection pill (expands to 36px full-width pill when sidebar text labels are shown)
        var circlePill = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        };
        item.CirclePill = circlePill;

        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        item.RowGrid = grid;

        var iconHost = new Grid { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var badge = new Border
        {
            Width = 18,
            Height = 18,
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        badge.Child = UiTheme.BuildStrokeIcon(item.IconGeoKey, 18, "IconDefaultBrush");
        item.BadgeWrap = badge;
        iconHost.Children.Add(badge);

        // Subtle running-task indicator dot on right-edge icon rail
        var runningDot = new Ellipse
        {
            Width = 5.5,
            Height = 5.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 0, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        runningDot.SetResourceReference(Shape.FillProperty, "SuccessBrush");
        item.RunningDot = runningDot;
        iconHost.Children.Add(runningDot);

        item.IconHost = iconHost;
        Grid.SetColumn(iconHost, 0);
        grid.Children.Add(iconHost);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        var title = new TextBlock { Text = name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        item.TitleText = title;
        textStack.Children.Add(title);

        var state = new TextBlock { Text = "", FontSize = 11, Margin = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
        state.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        item.BadgeText = state;
        textStack.Children.Add(state);

        item.TextStack = textStack;
        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        var rightPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrEmpty(shortcut))
        {
            var sc = new TextBlock { Text = shortcut, FontSize = 11, Opacity = 0.65, Margin = new Thickness(4, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            sc.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            item.ShortcutText = sc;
            rightPanel.Children.Add(sc);
        }

        if (supportsNewTask)
        {
            var plusBtn = new Button
            {
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = "新开独立「" + name + "」任务标签"
            };
            ApplyShellStyle(plusBtn, "IconButtonCompact");
            plusBtn.Width = 22;
            plusBtn.Height = 22;
            plusBtn.Content = UiTheme.BuildStrokeIcon("IconGeoPlus", 12, "IconDefaultBrush");
            AutomationProperties.SetName(plusBtn, "新建" + name + "任务");
            plusBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                CreateNewTask(key, null);
            };
            item.NewTaskBtn = plusBtn;
            rightPanel.Children.Add(plusBtn);
        }

        Grid.SetColumn(rightPanel, 2);
        grid.Children.Add(rightPanel);

        circlePill.Child = grid;
        var itemShell = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        itemShell.Children.Add(activeEdgeBar);
        itemShell.Children.Add(circlePill);
        rootBorder.Child = itemShell;

        Action activateNav = delegate
        {
            if (string.Equals(key, "home", StringComparison.OrdinalIgnoreCase))
            {
                // If Workspace drawer is open with hidden AI dock on a narrower window (< 1180),
                // clicking the AI rail icon first reveals the right AI dock or retracts the drawer cleanly.
                if (!IsCompactMode && !aiDockVisibleInWorkspace && GetCurrentWindowWidth() >= 920.0)
                    ToggleAiDockInWorkspace();
                else
                    SelectPage("home");
            }
            else
            {
                OpenOrFocusTool(key);
            }
        };

        rootBorder.MouseEnter += delegate { item.IsHovered = true; RefreshSingleNavVisual(item); };
        rootBorder.MouseLeave += delegate { item.IsHovered = false; RefreshSingleNavVisual(item); };
        rootBorder.GotKeyboardFocus += delegate { item.IsKeyboardFocused = true; RefreshSingleNavVisual(item); };
        rootBorder.LostKeyboardFocus += delegate { item.IsKeyboardFocused = false; RefreshSingleNavVisual(item); };
        rootBorder.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                activateNav();
            }
        };

        rootBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
        {
            if (IsInsideInteractiveControl(e.OriginalSource as DependencyObject, rootBorder)) return;
            activateNav();
        };

        rootBorder.MouseDown += delegate(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && supportsNewTask)
            {
                e.Handled = true;
                CreateNewTask(key, null);
            }
        };

        return item;
    }

    string ResolveActiveRailKey()
    {
        if (IsCompactMode)
            return IsNarrowHelpOpen ? "help" : "home";
        return string.IsNullOrWhiteSpace(current) ? "home" : current;
    }

    void RefreshNavVisualStates()
    {
        string activeKey = ResolveActiveRailKey();
        if (homeNavItem != null) RefreshSingleNavVisual(homeNavItem, activeKey);
        for (int i = 0; i < navItems.Count; i++)
            RefreshSingleNavVisual(navItems[i], activeKey);

        // Update Help button highlight cleanly (only ONE rail icon highlighted at a time!)
        var helpBtn = Get<Button>("NavHelpBtn");
        var helpIcon = Get<Border>("NavHelpIconSlot");
        var helpBar = Get<Border>("NavHelpActiveBar");
        bool helpActive = string.Equals(activeKey, "help", StringComparison.OrdinalIgnoreCase);
        if (helpBtn != null)
        {
            helpBtn.Tag = helpActive ? "Active" : null;
            if (helpActive)
                helpBtn.SetResourceReference(Button.BackgroundProperty, "NavSelectedBg");
            else
                helpBtn.ClearValue(Button.BackgroundProperty);
        }
        if (helpBar != null)
            helpBar.Visibility = helpActive ? Visibility.Visible : Visibility.Collapsed;
        if (helpIcon != null)
            helpIcon.Child = UiTheme.BuildStrokeIcon("IconGeoHelp", 18, helpActive ? "IconPrimaryBrush" : "IconDefaultBrush");
    }

    void RefreshSingleNavVisual(SidebarNavItem item)
    {
        RefreshSingleNavVisual(item, ResolveActiveRailKey());
    }

    void RefreshSingleNavVisual(SidebarNavItem item, string activeKey)
    {
        if (item == null || item.CirclePill == null) return;
        bool active = string.Equals(activeKey, item.Key, StringComparison.OrdinalIgnoreCase);
        if (item.ActiveEdgeBar != null)
            item.ActiveEdgeBar.Visibility = active ? Visibility.Visible : Visibility.Collapsed;

        if (active)
        {
            item.CirclePill.SetResourceReference(Border.BackgroundProperty, "NavSelectedBg");
            if (item.BadgeWrap != null)
                item.BadgeWrap.Child = UiTheme.BuildStrokeIcon(item.IconGeoKey, 18, "IconPrimaryBrush");
            if (item.TitleText != null)
            {
                item.TitleText.FontWeight = FontWeights.Medium;
                item.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            }
        }
        else if (item.IsHovered)
        {
            item.CirclePill.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            if (item.BadgeWrap != null)
                item.BadgeWrap.Child = UiTheme.BuildStrokeIcon(item.IconGeoKey, 18, "IconPrimaryBrush");
            if (item.TitleText != null)
            {
                item.TitleText.FontWeight = FontWeights.Normal;
                item.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            }
        }
        else
        {
            item.CirclePill.Background = Brushes.Transparent;
            if (item.BadgeWrap != null)
                item.BadgeWrap.Child = UiTheme.BuildStrokeIcon(item.IconGeoKey, 18, "IconDefaultBrush");
            if (item.TitleText != null)
            {
                item.TitleText.FontWeight = FontWeights.Normal;
                item.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
        }

        if (item.IsKeyboardFocused)
        {
            item.CirclePill.BorderThickness = new Thickness(2);
            item.CirclePill.SetResourceReference(Border.BorderBrushProperty, "FocusRingBrush");
        }
        else
        {
            item.CirclePill.BorderThickness = new Thickness(0);
            item.CirclePill.BorderBrush = Brushes.Transparent;
        }

        bool exp = isSidebarVisuallyExpanded;
        if (item.NewTaskBtn != null)
            item.NewTaskBtn.Visibility = exp && item.IsHovered ? Visibility.Visible : Visibility.Collapsed;
        if (item.ShortcutText != null)
            item.ShortcutText.Visibility = exp && !string.IsNullOrEmpty(item.Shortcut) && !(item.IsHovered && item.NewTaskBtn != null) ? Visibility.Visible : Visibility.Collapsed;
    }

    // ==================== Unified Compact AI <-> Workspace Mode Transitions ====================

    void EnterAiCompactView(bool focusInput)
    {
        if (isEnteringAiOrWorkspace) return;
        isEnteringAiOrWorkspace = true;
        try
        {
            CloseSidebarOverlay();
            CloseNarrowHelpOverlay();

            // Save active tab & scroll positions before collapsing Workspace visually
            if (!IsCompactMode && tabSplitHost != null && tabSplitHost.Tabs.Count > 0)
            {
                savedWorkspaceSnapshot = tabSplitHost.CaptureLayoutSnapshot();
            }

            current = "home";

            if (shellLayout != null && !shellLayout.IsCompact)
            {
                shellLayout.EnterCompactMode(true);
            }
            else
            {
                SyncShellChromeForMode(ShellWindowMode.Compact, false);
            }

            if (focusInput)
            {
                try { FocusAiInput(); } catch { }
            }
        }
        finally
        {
            isEnteringAiOrWorkspace = false;
        }
    }

    void EnterWorkspaceView(bool restoreSavedSnapshot)
    {
        if (isEnteringAiOrWorkspace) return;
        isEnteringAiOrWorkspace = true;
        try
        {
            CloseSidebarOverlay();
            CloseNarrowHelpOverlay();

            bool wasCompact = IsCompactMode;
            if (wasCompact && restoreSavedSnapshot && savedWorkspaceSnapshot != null && tabSplitHost != null && tabSplitHost.Tabs.Count > 0)
            {
                tabSplitHost.RestoreLayoutSnapshot(savedWorkspaceSnapshot);
            }

            if (tabSplitHost != null && tabSplitHost.ActiveTab != null)
            {
                current = tabSplitHost.ActiveTab.PluginKey;
            }

            if (shellLayout != null && shellLayout.IsCompact)
            {
                shellLayout.EnterWorkspaceMode(true);
            }
            else
            {
                SyncShellChromeForMode(ShellWindowMode.Workspace, false);
            }
        }
        finally
        {
            isEnteringAiOrWorkspace = false;
        }
    }

    // ==================== Multi-Tab Task Lifecycle ====================

    void ShowNewTabMenu()
    {
        var btn = Get<Button>("NewTabBtn");
        var menu = new ContextMenu();

        if (pluginManager != null)
        {
            for (int i = 0; i < pluginManager.Plugins.Count; i++)
            {
                var d = pluginManager.Plugins[i].Descriptor;
                string key = d.Key;
                var mi = new MenuItem
                {
                    Header = "新建 " + d.Name,
                    Icon = UiTheme.BuildStrokeIcon(d.GetEffectiveIconGeoKey(), 14, "IconDefaultBrush")
                };
                mi.Click += delegate { CreateNewTask(key, null); };
                menu.Items.Add(mi);
            }
        }

        menu.Items.Add(new Separator());
        var aiItem = new MenuItem
        {
            Header = "返回 AI 助手",
            InputGestureText = "Ctrl+1",
            Icon = UiTheme.BuildStrokeIcon("IconGeoAi", 14, "IconDefaultBrush")
        };
        aiItem.Click += delegate { SelectPage("home"); };
        menu.Items.Add(aiItem);

        if (btn != null && btn.IsVisible)
        {
            menu.PlacementTarget = btn;
            menu.Placement = PlacementMode.Bottom;
        }
        else
        {
            menu.PlacementTarget = win;
            menu.Placement = PlacementMode.Center;
        }
        menu.IsOpen = true;
    }

    public void SelectPage(string key)
    {
        if (string.IsNullOrWhiteSpace(key)
            || string.Equals(key, "home", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, "ai", StringComparison.OrdinalIgnoreCase))
        {
            EnterAiCompactView(true);
            return;
        }
        if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase))
        {
            OpenContextualHelp();
            return;
        }
        if (string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase))
        {
            OpenSettings(null, null);
            return;
        }
        OpenOrFocusTool(key);
    }

    /// <summary>
    /// Unified single AI entry point (recursion-free compatibility wrapper).
    /// Always returns to the single Compact AI view without spawning a second tab.
    /// </summary>
    public void OpenOrFocusAiAssistant()
    {
        // When Workspace drawer is open and AI dock is visible on the right, keep the drawer open
        // and focus the right-docked AI composer (so AI chat turns / follow-ups never jar the user).
        // When AI dock is hidden in a narrow Workspace or we're already in Compact mode, show/focus AI cleanly.
        if (!IsCompactMode)
        {
            if (aiDockVisibleInWorkspace && GetCurrentWindowWidth() >= 920.0)
            {
                try { FocusAiInput(); } catch { }
                return;
            }
            if (GetCurrentWindowWidth() >= 920.0)
            {
                aiDockVisibleInWorkspace = true;
                userToggledAiDockInWorkspace = true;
                ApplyWorkspaceDrawerColumns();
                UpdateResponsiveChrome();
                try { FocusAiInput(); } catch { }
                return;
            }
        }
        EnterAiCompactView(true);
    }

    public bool IsTaskOpen(string taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId) || tabSplitHost == null) return false;
        return tabSplitHost.FindTab(taskId) != null;
    }

    public bool ActivateTaskById(string taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId) || tabSplitHost == null) return false;
        var tab = tabSplitHost.FindTab(taskId);
        if (tab == null) return false;

        // Mount target tab BEFORE expanding window so the expanded frame is already populated with zero flash!
        bool wasCompact = IsCompactMode;
        tabSplitHost.ActivateTab(taskId, null);
        if (wasCompact && savedWorkspaceSnapshot != null)
            tabSplitHost.RestoreScrollOffsetForTab(taskId, savedWorkspaceSnapshot);
        EnterWorkspaceView(false);
        return true;
    }

    /// <summary>
    /// Single-click right rail / shortcut / command behavior:
    /// Validates tool first; mounts tool view BEFORE expanding to Workspace so there is zero blank flash.
    /// </summary>
    public IToolTaskSession OpenOrFocusTool(string pluginKey)
    {
        if (string.IsNullOrWhiteSpace(pluginKey)
            || string.Equals(pluginKey, "home", StringComparison.OrdinalIgnoreCase)
            || string.Equals(pluginKey, "ai", StringComparison.OrdinalIgnoreCase))
        {
            EnterAiCompactView(true);
            return null;
        }
        if (string.Equals(pluginKey, "help", StringComparison.OrdinalIgnoreCase))
        {
            OpenContextualHelp();
            return null;
        }
        if (pluginManager == null) return null;

        IToolPlugin plugin = pluginManager.Get(pluginKey);
        if (plugin == null) return null; // Invalid plugin never triggers expansion

        IToolTaskSession recent = pluginManager.GetMostRecentSession(plugin.Descriptor.Key);
        if (recent != null && tabSplitHost != null && tabSplitHost.FindTab(recent.TaskId) != null)
        {
            bool wasCompact = IsCompactMode;
            tabSplitHost.ActivateTab(recent.TaskId, null);
            if (wasCompact && savedWorkspaceSnapshot != null)
                tabSplitHost.RestoreScrollOffsetForTab(recent.TaskId, savedWorkspaceSnapshot);
            EnterWorkspaceView(false);
            return recent;
        }

        return CreateNewTask(plugin.Descriptor.Key, null);
    }

    /// <summary>
    /// Always spawns a new independent task tab isolated by TaskId, mounting view BEFORE expanding Workspace.
    /// </summary>
    public IToolTaskSession CreateNewTask(string pluginKey, ToolPrefillPayload prefill = null)
    {
        if (pluginManager == null || tabSplitHost == null || string.IsNullOrWhiteSpace(pluginKey))
            return null;

        IToolPlugin plugin = pluginManager.Get(pluginKey);
        if (plugin == null) return null;

        IToolTaskSession session = pluginManager.CreateTaskSession(plugin.Descriptor.Key, pluginHost, settings, root, prefill);
        if (session == null) return null;

        string baseName = plugin.Descriptor.Name;
        string slotTitle = !string.IsNullOrWhiteSpace(session.Title) ? session.Title : baseName;
        sessionSlotTitles[session.TaskId] = slotTitle;

        var tab = new TabItemModel(session.TaskId, session.PluginKey, baseName, session.View)
        {
            Closable = true,
            IconGeoKey = plugin.Descriptor.GetEffectiveIconGeoKey(),
            HelpTopicId = !string.IsNullOrEmpty(session.HelpTopicId) ? session.HelpTopicId : plugin.Descriptor.GetEffectiveHelpTopicId(),
            Subtitle = session.Subtitle ?? "",
            ModeBadge = ResolveModeBadgeText(session, session.GetSnapshot()),
            IsBusy = session.IsBusy,
            Tag = session
        };

        session.StateChanged += OnSessionStateChanged;

        // Mount & activate new tab FIRST so WorkspaceHost already holds the live tool view on frame 0 of expansion!
        tabSplitHost.AddTab(tab, true, null);
        RefreshPluginTabTitles(session.PluginKey);
        SyncSessionBridgesForTab(tab);

        EnterWorkspaceView(false);
        UpdateResponsiveChrome();

        RecordSessionAsRecent(session, plugin.Descriptor);

        if (prefill != null && prefill.HasMissingFields && win != null)
        {
            win.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                try
                {
                    session.OnActivated();
                    string firstField = prefill.MissingFields[0];
                    if (session.View != null && !string.IsNullOrWhiteSpace(firstField))
                    {
                        var ctrl = FindFieldControl(session.View, firstField);
                        if (ctrl != null)
                        {
                            ctrl.Focus();
                            Keyboard.Focus(ctrl);
                        }
                    }
                }
                catch { }
            }));
        }

        return session;
    }

    public void CloseTask(string taskId)
    {
        if (tabSplitHost == null || string.IsNullOrEmpty(taskId)) return;
        tabSplitHost.CloseTab(taskId, false);
    }

    void RefreshPluginTabTitles(string pluginKey)
    {
        if (tabSplitHost == null || pluginManager == null || string.IsNullOrWhiteSpace(pluginKey)) return;
        var plugin = pluginManager.Get(pluginKey);
        string baseName = plugin != null ? plugin.Descriptor.Name : pluginKey;

        var sameTabs = tabSplitHost.Tabs
            .Where(t => string.Equals(t.PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (sameTabs.Count <= 1)
        {
            for (int i = 0; i < sameTabs.Count; i++)
                tabSplitHost.UpdateTabMetadata(sameTabs[i].Id, baseName, null, null, null);
        }
        else
        {
            for (int i = 0; i < sameTabs.Count; i++)
            {
                string slotTitle;
                if (!sessionSlotTitles.TryGetValue(sameTabs[i].Id, out slotTitle)
                    || string.IsNullOrWhiteSpace(slotTitle)
                    || string.Equals(slotTitle, baseName, StringComparison.Ordinal))
                {
                    char letter = (char)('A' + (i % 26));
                    slotTitle = baseName + " · " + letter;
                    sessionSlotTitles[sameTabs[i].Id] = slotTitle;
                }
                tabSplitHost.UpdateTabMetadata(sameTabs[i].Id, slotTitle, null, null, null);
            }
        }
    }

    void OnSessionStateChanged(IToolTaskSession session)
    {
        if (session == null || win == null || win.Dispatcher.HasShutdownStarted) return;
        win.Dispatcher.BeginInvoke(new Action(delegate
        {
            // Background task progress updates NEVER trigger window expansion!
            if (tabSplitHost == null) return;
            var snap = session.GetSnapshot();
            string modeBadge = ResolveModeBadgeText(session, snap);
            tabSplitHost.UpdateTabMetadata(session.TaskId, null, session.Subtitle ?? "", modeBadge, session.IsBusy);

            if (!string.IsNullOrWhiteSpace(session.Subtitle) || session.RunState == TaskRunState.Completed)
            {
                var p = pluginManager != null ? pluginManager.Get(session.PluginKey) : null;
                RecordSessionAsRecent(session, p != null ? p.Descriptor : null);
            }
            RefreshWork();
        }));
    }

    static string ResolveModeBadgeText(IToolTaskSession session, TaskStateSnapshot snap)
    {
        if (session != null && session.IsBusy) return "运行中";
        if (snap == null || snap.CustomData == null) return "";

        object raw = null;
        if (snap.CustomData.TryGetValue("viewMode", out raw) && raw != null)
            return FormatLocalizedModeBadge(Convert.ToString(raw));
        if (snap.CustomData.TryGetValue("previewMode", out raw) && raw != null)
            return FormatLocalizedModeBadge(Convert.ToString(raw));
        return "";
    }

    static string FormatLocalizedModeBadge(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim().ToLowerInvariant();
        if (s == "source" || s == "original") return "原页";
        if (s == "keys") return "键位图";
        if (s == "logo") return "Logo";
        if (s == "sheet") return "整版";
        if (s == "single") return "单码";
        if (s == "diff") return "差异";
        if (s == "pair") return "并排";
        if (s == "old" || s == "before") return "旧版";
        if (s == "new" || s == "after") return "新版";
        if (s == "library") return "盒型库";
        if (s == "canvas") return "画布";
        return raw.Trim();
    }

    void OnActiveTabChanged(TabItemModel activeTab)
    {
        if (activeTab == null)
        {
            if (tabSplitHost == null || tabSplitHost.Tabs.Count == 0)
            {
                savedWorkspaceSnapshot = null;
                EnterAiCompactView(true);
            }
            return;
        }

        // If user is currently in Compact AI mode and a hidden tab change occurred programmatically,
        // do NOT force expand unless it came through Workspace navigation (handled by EnterWorkspaceView).
        if (!IsCompactMode)
        {
            current = activeTab.PluginKey;
        }

        var session = activeTab.Tag as IToolTaskSession;
        if (session != null && pluginManager != null)
        {
            pluginManager.MarkSessionActivated(session.TaskId);
            try { session.OnActivated(); } catch { }
        }

        SyncSessionBridgesForTab(activeTab);
        RefreshNavVisualStates();
        UpdateWindowTitle();
        RefreshWork();
    }

    void SyncSessionBridgesForTab(TabItemModel tab)
    {
        if (tab == null) return;
        var session = tab.Tag as IToolTaskSession;
        if (session == null) return;

        var extSession = session as ExtractorSession;
        if (extSession != null)
            SetActiveExtractorSession(extSession);

        SyncSerialAndProofBridge(session);
    }

    bool OnTabClosing(TabItemModel tab)
    {
        if (tab == null) return true;
        var session = tab.Tag as IToolTaskSession;
        if (session != null && session.IsBusy)
        {
            bool ok = UiFeedback.Confirm(
                win,
                "任务正在运行",
                "「" + tab.Title + "」仍在执行中。关闭标签将取消当前任务，是否继续？",
                "停止并关闭",
                "保留标签",
                true);
            if (!ok) return false;
            try { session.CancelWork(); } catch { }
        }
        return true;
    }

    void OnTabClosed(TabItemModel tab)
    {
        if (tab == null) return;
        var session = tab.Tag as IToolTaskSession;
        if (session != null)
        {
            session.StateChanged -= OnSessionStateChanged;
            sessionSlotTitles.Remove(session.TaskId);
            if (pluginManager != null) pluginManager.CloseSession(session.TaskId);
            RefreshPluginTabTitles(tab.PluginKey);
        }

        // Clean stale references from saved workspace snapshot
        if (savedWorkspaceSnapshot != null)
        {
            if (string.Equals(savedWorkspaceSnapshot.Pane0TabId, tab.Id, StringComparison.OrdinalIgnoreCase))
                savedWorkspaceSnapshot.Pane0TabId = "";
            if (string.Equals(savedWorkspaceSnapshot.Pane1TabId, tab.Id, StringComparison.OrdinalIgnoreCase))
                savedWorkspaceSnapshot.Pane1TabId = "";
            if (string.Equals(savedWorkspaceSnapshot.ActiveTabId, tab.Id, StringComparison.OrdinalIgnoreCase))
                savedWorkspaceSnapshot.ActiveTabId = "";
        }

        // Closing the last tool tab returns cleanly to Compact AI mode!
        if (tabSplitHost != null && tabSplitHost.Tabs.Count == 0)
        {
            savedWorkspaceSnapshot = null;
            EnterAiCompactView(true);
        }
        else
        {
            UpdateResponsiveChrome();
        }
    }

    // ==================== F1 Built-in Help (Narrow Inline Overlay vs Workspace Single Tab) ====================

    void OnNavHelpClicked()
    {
        if (IsCompactMode && IsNarrowHelpOpen)
        {
            CloseNarrowHelpOverlay();
            return;
        }
        OpenContextualHelp();
    }

    public void OpenContextualHelp()
    {
        if (IsCompactMode)
        {
            OpenHelp(HelpTopicIds.Home);
            return;
        }

        string topicId = HelpTopicIds.QuickStart;
        if (tabSplitHost != null)
        {
            TabItemModel sourceTab = tabSplitHost.ActiveTab;
            if (sourceTab != null && !sourceTab.IsHelpTab)
            {
                var session = sourceTab.Tag as IToolTaskSession;
                if (session != null && !string.IsNullOrWhiteSpace(session.HelpTopicId))
                    topicId = session.HelpTopicId;
                else if (!string.IsNullOrWhiteSpace(sourceTab.HelpTopicId))
                    topicId = sourceTab.HelpTopicId;
                else
                    topicId = sourceTab.PluginKey;
            }
        }
        OpenHelp(topicId);
    }

    void EnsureHelpView(string targetTopic)
    {
        if (helpView == null)
        {
            helpView = new HelpCenterView(pluginManager, targetTopic);
        }
        else
        {
            helpView.SyncPluginTopics(pluginManager);
            helpView.NavigateToTopic(targetTopic);
        }
    }

    public void OpenHelp(string topicId)
    {
        string targetTopic = string.IsNullOrWhiteSpace(topicId) ? HelpTopicIds.QuickStart : topicId;
        EnsureHelpView(targetTopic);

        // In Compact mode: show help inline inside NarrowHelpHost WITHOUT expanding window
        if (IsCompactMode)
        {
            CloseSidebarOverlay();
            if (tabSplitHost != null) tabSplitHost.DetachViewFromHost(helpView);
            var body = Get<ContentControl>("NarrowHelpBody");
            if (body != null && !ReferenceEquals(body.Content, helpView))
            {
                DetachFromLogicalParent(helpView);
                body.Content = helpView;
            }
            Show("NarrowHelpHost", true);
            RefreshNavVisualStates();
            return;
        }

        if (tabSplitHost == null) return;
        CloseNarrowHelpOverlay();

        if (helpTab == null)
        {
            helpTab = new TabItemModel("help", "help", "帮助中心", helpView)
            {
                Closable = true,
                IsHelpTab = true,
                IconGeoKey = "IconGeoHelp",
                HelpTopicId = targetTopic
            };
        }
        else
        {
            helpTab.View = helpView;
            helpTab.HelpTopicId = targetTopic;
        }

        tabSplitHost.OpenHelpTab(helpTab);
    }

    public void CloseNarrowHelpOverlay()
    {
        var body = Get<ContentControl>("NarrowHelpBody");
        if (body != null && body.Content != null)
            body.Content = null;
        if (IsNarrowHelpOpen)
        {
            Show("NarrowHelpHost", false);
            RefreshNavVisualStates();
            if (IsCompactMode)
            {
                try { FocusAiInput(); } catch { }
            }
        }
    }

    static void DetachFromLogicalParent(FrameworkElement el)
    {
        if (el == null) return;
        DependencyObject parent = LogicalTreeHelper.GetParent(el);
        if (parent == null) return;
        var cc = parent as ContentControl;
        if (cc != null) { cc.Content = null; return; }
        var dec = parent as Decorator;
        if (dec != null) { dec.Child = null; return; }
        var pnl = parent as Panel;
        if (pnl != null) { pnl.Children.Remove(el); }
    }

    // ==================== Standalone Settings Window (Never Expands Main Window) ====================

    public void OpenSettings(string sectionKey = null, string pluginKey = null)
    {
        string mapped = MapSettingsSectionKey(sectionKey);
        if (settingsWin != null && settingsWin.IsLoaded)
        {
            settingsWin.NavigateTo(mapped, pluginKey);
            if (settingsWin.WindowState == WindowState.Minimized)
                settingsWin.WindowState = WindowState.Normal;
            settingsWin.Activate();
            return;
        }

        settingsWin = new SettingsWindow(settings, pluginManager, mapped, pluginKey);
        if (win != null && win.IsLoaded)
            settingsWin.Owner = win;

        settingsWin.AppearanceChanged += delegate
        {
            UiMotion.UserReducedMotion = settings.ReduceMotion;
            bool effectiveDark = settings.ResolveEffectiveDarkTheme();
            if (UiTheme.IsDark != effectiveDark)
                UiTheme.ApplyTheme(effectiveDark);
        };
        settingsWin.LayoutDockSideChanged += delegate(ShellDockSide nextSide)
        {
            SetDockSide(nextSide, true);
        };
        settingsWin.OutputRootChanged += delegate(string newRoot)
        {
            if (!string.IsNullOrWhiteSpace(newRoot))
                SetGlobalOutputRoot(newRoot, false);
        };
        settingsWin.SettingsSaved += delegate
        {
            RefreshComposerEngineBadge();
        };
        settingsWin.Closed += delegate { settingsWin = null; };
        settingsWin.Show();
    }

    static string MapSettingsSectionKey(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return SettingsWindow.SectionAppearance;
        string s = raw.Trim().ToLowerInvariant();
        if (s == "ai" || s == "ai-connection") return SettingsWindow.SectionAiConnection;
        if (s == "ai-policy" || s == "policy") return SettingsWindow.SectionAiPolicy;
        if (s == "files" || s == "output") return SettingsWindow.SectionFiles;
        if (s == "shortcuts") return SettingsWindow.SectionShortcuts;
        if (s == "plugins" || s == "extensions") return SettingsWindow.SectionPlugins;
        if (s == "general" || s == "appearance") return SettingsWindow.SectionAppearance;
        return raw;
    }

    public void OpenSettingsDrawer() { OpenSettings(null, null); }
    public void CloseSettingsDrawer() { if (settingsWin != null) { try { settingsWin.Close(); } catch { } } }

    // ==================== Recent Tasks Persistence & Restore ====================

    void RecordSessionAsRecent(IToolTaskSession session, PluginDescriptor desc)
    {
        if (session == null || settings == null) return;
        string title = !string.IsNullOrWhiteSpace(session.Subtitle) ? session.Subtitle : session.Title;
        if (string.IsNullOrWhiteSpace(title)) title = desc != null ? desc.Name : session.PluginKey;

        var rec = new RecentTaskRecord
        {
            TaskId = session.TaskId,
            PluginKey = session.PluginKey,
            PluginName = desc != null ? desc.Name : ResolvePluginDisplayName(session.PluginKey),
            IconGeoKey = desc != null ? desc.GetEffectiveIconGeoKey() : ResolvePluginIconGeoKey(session.PluginKey),
            Title = title,
            Subtitle = session.StatusText ?? "",
            OutputDir = !string.IsNullOrEmpty(session.LastOutputDir) ? session.LastOutputDir : session.OutputRoot
        };

        var snap = session.GetSnapshot();
        if (snap != null && snap.CustomData != null)
        {
            object filesObj;
            if (snap.CustomData.TryGetValue("files", out filesObj))
            {
                var strEnum = filesObj as IEnumerable<string>;
                if (strEnum != null) rec.FilePaths = strEnum.ToList();
            }
            object paramsObj;
            if (snap.CustomData.TryGetValue("parameters", out paramsObj))
            {
                var paramDict = paramsObj as Dictionary<string, object>;
                if (paramDict != null && paramDict.Count > 0)
                    rec.Parameters = OutputPathGuard.CloneDictionary(paramDict);
            }
        }
        RecordRecentTask(rec);
    }

    public void RecordRecentTask(RecentTaskRecord record)
    {
        if (settings == null || record == null) return;
        bool allowSave = !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults;
        settings.AddRecentTask(record, 12, allowSave);
        RebuildHomeRecentTasks();
    }

    public void RestoreRecentTask(RecentTaskRecord record)
    {
        if (record == null || string.IsNullOrWhiteSpace(record.PluginKey)) return;

        // 1. Live tab still open by TaskId -> focus directly without recreating
        if (!string.IsNullOrEmpty(record.TaskId) && tabSplitHost != null && tabSplitHost.FindTab(record.TaskId) != null)
        {
            ActivateTaskById(record.TaskId);
            return;
        }

        // 2. Closed task -> rebuild from snapshot; check for missing files explicitly
        List<string> existingFiles = new List<string>();
        List<string> missingFiles = new List<string>();
        if (record.FilePaths != null)
        {
            for (int i = 0; i < record.FilePaths.Count; i++)
            {
                string fp = record.FilePaths[i];
                if (string.IsNullOrWhiteSpace(fp)) continue;
                if (File.Exists(fp) || Directory.Exists(fp))
                    existingFiles.Add(fp);
                else
                    missingFiles.Add(System.IO.Path.GetFileName(fp));
            }
        }

        ToolPrefillPayload prefill = null;
        if ((record.Parameters != null && record.Parameters.Count > 0)
            || existingFiles.Count > 0
            || missingFiles.Count > 0)
        {
            prefill = new ToolPrefillPayload
            {
                PluginKey = record.PluginKey,
                Parameters = OutputPathGuard.CloneDictionary(record.Parameters),
                AttachedFiles = existingFiles.ToArray(),
                OpenNewTask = true,
                AutoRunWhenValid = false
            };
            if (missingFiles.Count > 0)
            {
                prefill.MarkMissing("files", "原文件已移动或丢失，请重新选择文件：" + string.Join("、", missingFiles.ToArray()));
            }
        }

        IToolTaskSession created = CreateNewTask(record.PluginKey, prefill);
        if (created != null && missingFiles.Count > 0)
        {
            UiFeedback.ToastWarning("部分原文件已丢失（" + string.Join("、", missingFiles.ToArray()) + "），请重新选择后再执行。", win);
        }
    }

    // ==================== Command Palette (Ctrl+K, Clamped for Narrow & Expanded Modes) ====================

    void InitializeCommandPalette()
    {
        var backdrop = Get<Border>("PaletteBackdrop");
        if (backdrop != null) backdrop.MouseLeftButtonDown += delegate { CloseCommandPalette(); };

        var input = Get<TextBox>("PaletteInput");
        if (input != null)
        {
            TextCompositionManager.AddPreviewTextInputStartHandler(input, delegate { isPaletteImeComposing = true; });
            TextCompositionManager.AddPreviewTextInputUpdateHandler(input, delegate { isPaletteImeComposing = true; });
            TextCompositionManager.AddPreviewTextInputHandler(input, delegate { isPaletteImeComposing = false; });

            input.TextChanged += delegate
            {
                var ph = Get<TextBlock>("PalettePlaceholder");
                if (ph != null) ph.Visibility = string.IsNullOrEmpty(input.Text) ? Visibility.Visible : Visibility.Collapsed;
                PopulatePaletteResults(input.Text ?? "");
            };
            input.PreviewKeyDown += OnPaletteKeyDown;
        }

        var list = Get<ListBox>("PaletteList");
        if (list != null)
        {
            list.MouseLeftButtonUp += delegate
            {
                var lbi = list.SelectedItem as ListBoxItem;
                if (lbi != null) ExecutePaletteEntry(lbi.Tag as PaletteEntry);
            };
        }
    }

    public void ToggleCommandPalette()
    {
        if (IsOverlayVisible("CommandPaletteOverlay")) CloseCommandPalette();
        else OpenCommandPalette();
    }

    public void OpenCommandPalette()
    {
        CloseEnvCheckOverlay();
        CloseSidebarOverlay();
        UpdateResponsiveChrome();

        var overlay = Get<Grid>("CommandPaletteOverlay");
        if (overlay != null)
        {
            overlay.Visibility = Visibility.Visible;
            UiMotion.FadeIn(overlay, UiMotion.MenuDropdownMs);
        }
        var card = Get<Border>("PaletteCard");
        if (card != null) UiMotion.SlideFadeIn(card, 0, -8, UiMotion.MenuDropdownMs);

        var input = Get<TextBox>("PaletteInput");
        if (input != null)
        {
            isPaletteImeComposing = false;
            input.Text = "";
            PopulatePaletteResults("");
            input.Focus();
            Keyboard.Focus(input);
        }
    }

    public void CloseCommandPalette()
    {
        if (!IsOverlayVisible("CommandPaletteOverlay")) return;
        Show("CommandPaletteOverlay", false);
        if (IsCompactMode && !IsNarrowHelpOpen)
        {
            try { FocusAiInput(); } catch { }
        }
    }

    void OnPaletteKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.ImeProcessed || isPaletteImeComposing) return;
        var list = Get<ListBox>("PaletteList");
        if (list == null) return;
        if (e.Key == Key.Down)
        {
            if (list.Items.Count > 0)
                list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (list.Items.Count > 0)
                list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            var lbi = list.SelectedItem as ListBoxItem;
            if (lbi != null) ExecutePaletteEntry(lbi.Tag as PaletteEntry);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseCommandPalette();
            e.Handled = true;
        }
    }

    void ExecutePaletteEntry(PaletteEntry entry)
    {
        CloseCommandPalette();
        if (entry != null && entry.Run != null)
            entry.Run();
    }

    static bool FuzzyMatch(string haystack, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        if (string.IsNullOrWhiteSpace(haystack)) return false;
        string h = haystack.ToLowerInvariant();
        string q = query.Trim().ToLowerInvariant();
        if (h.Contains(q)) return true;
        int pos = 0;
        for (int i = 0; i < q.Length; i++)
        {
            pos = h.IndexOf(q[i], pos);
            if (pos < 0) return false;
            pos++;
        }
        return true;
    }

    void PopulatePaletteResults(string query)
    {
        var list = Get<ListBox>("PaletteList");
        if (list == null) return;
        list.Items.Clear();
        paletteEntries.Clear();

        string q = (query ?? "").Trim();

        // 1. All registered tools + New Task entries
        if (pluginManager != null)
        {
            for (int i = 0; i < pluginManager.Plugins.Count; i++)
            {
                var p = pluginManager.Plugins[i];
                var d = p.Descriptor;
                string search = d.Name + " " + d.Key + " " + d.Summary + " " + PluginCategory.DisplayName(d.Category) + " "
                    + (d.Keywords != null ? string.Join(" ", d.Keywords) : "");
                if (FuzzyMatch(search, q))
                {
                    string key = d.Key;
                    paletteEntries.Add(new PaletteEntry
                    {
                        Title = d.Name,
                        Subtitle = d.Summary,
                        Badge = string.IsNullOrEmpty(d.Shortcut) ? PluginCategory.DisplayName(d.Category) : d.Shortcut,
                        IconGeoKey = d.GetEffectiveIconGeoKey(),
                        Run = delegate { OpenOrFocusTool(key); }
                    });
                }
                if (FuzzyMatch("新建任务 " + d.Name + " " + d.Key, q))
                {
                    string key = d.Key;
                    paletteEntries.Add(new PaletteEntry
                    {
                        Title = "新建「" + d.Name + "」独立任务标签",
                        Subtitle = "多开新实例，与已有任务完全隔离",
                        Badge = "新标签",
                        IconGeoKey = "IconGeoPlus",
                        Run = delegate { CreateNewTask(key, null); }
                    });
                }
            }
        }

        // 2. Shell, Help, Settings & Workspace Commands
        if (pluginManager != null && pluginManager.Get("dieline") != null)
        {
            if (FuzzyMatch("打开包装刀线盒型库 148 种盒型 飞机盒 天地盒 双插盒 刀线 dieline library", q))
            {
                paletteEntries.Add(new PaletteEntry
                {
                    Title = "打开包装刀线盒型库（148 种盒型）",
                    Subtitle = "按分类、收藏、最近使用或自定义模板检索全部盒型（含厂用飞机盒 N15–N22）",
                    Badge = "盒型库",
                    IconGeoKey = "IconGeoDieline",
                    Run = delegate
                    {
                        var sess = OpenOrFocusTool("dieline");
                        if (sess != null)
                        {
                            var libArgs = new Dictionary<string, object>();
                            libArgs["openLibrary"] = true;
                            try { sess.ExecuteAiCommand("dieline_search_boxes", libArgs, null, CancellationToken.None); }
                            catch { }
                        }
                    }
                });
            }
        }

        bool mirrored = IsMirroredLayout;
        AddPaletteCommand(q, "收起工具抽屉，返回纯 AI 窄窗", mirrored ? "收起右侧工具抽屉（保留所有已打开的任务标签）" : "收起左侧工具抽屉（保留所有已打开的任务标签）", "Ctrl+1", mirrored ? "IconGeoDrawerCollapseLeft" : "IconGeoDrawerCollapse", delegate { SelectPage("home"); });

        AddPaletteCommand(q, IsAiPanelWide() ? "收窄 AI 对话面板宽度" : "加宽 AI 对话面板宽度", IsCompactMode ? (mirrored ? "在 380 与 580 宽度间一键切换（也可拖拽窗口右边缘自由调宽）" : "在 380 与 580 宽度间一键切换（也可拖拽窗口左边缘自由调宽）") : "在 340 与 540 宽度间一键切换（也可拖动中间分隔条自由调宽）", "AI", "IconGeoAi", delegate { ToggleAiPanelWide(); });

        if (!IsCompactMode)
        {
            AddPaletteCommand(
                q,
                aiDockVisibleInWorkspace ? (mirrored ? "隐藏左侧 AI 对话栏" : "隐藏右侧 AI 对话栏") : (mirrored ? "显示左侧 AI 对话栏" : "显示右侧 AI 对话栏"),
                mirrored ? "在工具抽屉模式下显示或隐藏左侧 AI 栏" : "在工具抽屉模式下显示或隐藏右侧 AI 栏",
                "AI",
                "IconGeoAi",
                delegate { ToggleAiDockInWorkspace(); });
        }

        AddPaletteCommand(
            q,
            mirrored ? "切换右侧默认布局" : "切换左侧镜像布局",
            mirrored ? "恢复导航栏与 AI 栏在右侧，工作区向左展开" : "将导航栏与 AI 栏镜像至左侧，工作区向右展开",
            "布局",
            mirrored ? "IconGeoDockRight" : "IconGeoDockLeft",
            delegate { ToggleMirroredLayout(true); });

        AddPaletteCommand(q, "打开内置帮助中心", IsCompactMode ? "在窄窗内查看离线帮助" : "在工作区标签页中打开当前工具对应的离线帮助主题", "F1", "IconGeoHelp", delegate { OpenContextualHelp(); });
        AddPaletteCommand(q, "打开独立设置窗口", "配置主题、输出目录、AI 连接与插件默认值", "Ctrl+,", "IconGeoSettings", delegate { OpenSettings(null, null); });
        AddPaletteCommand(q, UiTheme.IsDark ? "切换为浅色主题" : "切换为深色主题", "即时切换浅色 / 深色主题", "外观", UiTheme.IsDark ? "IconGeoSun" : "IconGeoMoon", delegate { ToggleTheme(); });
        AddPaletteCommand(q, mirrored ? "展开 / 收起左侧导航栏" : "展开 / 收起右侧导航栏", IsCompactMode ? "在窄窗内暂显工具名称与搜索" : (mirrored ? "切换左侧图标列与文字标签" : "切换右侧图标列与文字标签"), "Ctrl+B", mirrored ? "IconGeoPanelLeft" : "IconGeoSidebar", delegate { ToggleSidebarManual(); });
        AddPaletteCommand(q, "运行环境自检", "查看 PDFium、OCR 与插件加载报告", "诊断", "IconGeoCheck", delegate { OpenEnvCheckOverlay(); });
        AddPaletteCommand(q, "打开默认输出目录", root, "目录", "IconGeoFolder", delegate { Launch(root); });
        AddPaletteCommand(q, "打开 Plugins 扩展目录", GetExternalPluginDir(), "扩展", "IconGeoExt", delegate { OpenExternalPluginsFolder(); });

        // 3. Direct AI execution when query is typed
        if (!string.IsNullOrWhiteSpace(q))
        {
            string ask = q;
            paletteEntries.Add(new PaletteEntry
            {
                Title = "发送指令给 AI：" + ask,
                Subtitle = "智能预填参数或在 AI 对话中处理",
                Badge = "Enter",
                IconGeoKey = "IconGeoAi",
                Run = async delegate { await SubmitHomeAiPromptAsync(ask, null); }
            });
        }

        for (int i = 0; i < paletteEntries.Count; i++)
        {
            var e = paletteEntries[i];
            var lbi = new ListBoxItem { Tag = e, Padding = new Thickness(10, 6, 10, 6) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new Border { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            badge.Child = UiTheme.BuildStrokeIcon(e.IconGeoKey, 15, "IconDefaultBrush");
            Grid.SetColumn(badge, 0);
            g.Children.Add(badge);

            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock { Text = e.Title, FontSize = 13, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            txtStack.Children.Add(t);
            if (!string.IsNullOrWhiteSpace(e.Subtitle))
            {
                var sub = new TextBlock { Text = e.Subtitle, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                txtStack.Children.Add(sub);
            }
            Grid.SetColumn(txtStack, 1);
            g.Children.Add(txtStack);

            if (!string.IsNullOrEmpty(e.Badge))
            {
                var b = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 2, 7, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                b.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                var bt = new TextBlock { Text = e.Badge, FontSize = 11 };
                bt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                b.Child = bt;
                Grid.SetColumn(b, 2);
                g.Children.Add(b);
            }

            lbi.Content = g;
            list.Items.Add(lbi);
        }

        if (list.Items.Count > 0) list.SelectedIndex = 0;
        var countText = Get<TextBlock>("PaletteCountText");
        if (countText != null) countText.Text = list.Items.Count + " 项结果";
    }

    void AddPaletteCommand(string query, string title, string subtitle, string badge, string iconGeoKey, Action run)
    {
        if (!FuzzyMatch(title + " " + subtitle + " " + badge, query)) return;
        paletteEntries.Add(new PaletteEntry
        {
            Title = title,
            Subtitle = subtitle,
            Badge = badge,
            IconGeoKey = iconGeoKey,
            Run = run
        });
    }

    // ==================== Environment Self-Check Overlay (with Diagnostic Copy) ====================

    void InitializeEnvCheckOverlay()
    {
        var backdrop = Get<Border>("EnvCheckBackdrop");
        if (backdrop != null) backdrop.MouseLeftButtonDown += delegate { CloseEnvCheckOverlay(); };
    }

    public void OpenEnvCheckOverlay()
    {
        CloseCommandPalette();
        CloseSidebarOverlay();
        UpdateResponsiveChrome();
        RebuildEnvCheckContent();
        var overlay = Get<Grid>("EnvCheckOverlay");
        if (overlay != null)
        {
            overlay.Visibility = Visibility.Visible;
            UiMotion.FadeIn(overlay, UiMotion.MenuDropdownMs);
        }
    }

    public void CloseEnvCheckOverlay()
    {
        Show("EnvCheckOverlay", false);
    }

    void RebuildEnvCheckContent()
    {
        var host = Get<ContentControl>("EnvCheckHost");
        if (host == null) return;

        var diagText = new StringBuilder();
        diagText.AppendLine(ToolboxIdentity.DisplayTitle + " (" + ToolboxIdentity.VersionString + ") 环境自检报告");

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var hdr = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(16, 0, 10, 0) };
        hdr.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");
        var hg = new Grid();
        var title = new TextBlock { Text = "运行环境自检与插件加载报告", FontSize = 14, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        hg.Children.Add(title);

        var closeBtn = new Button { HorizontalAlignment = HorizontalAlignment.Right };
        ApplyShellStyle(closeBtn, "IconButtonCompact");
        UiTheme.ConfigureIconButton(closeBtn, "IconGeoClose", 12, "关闭", "Esc", "IconDefaultBrush");
        closeBtn.Click += delegate { CloseEnvCheckOverlay(); };
        hg.Children.Add(closeBtn);
        hdr.Child = hg;
        rootGrid.Children.Add(hdr);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16, 12, 16, 12) };
        var body = new StackPanel();
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;

        bool hasPdf = File.Exists(System.IO.Path.Combine(baseDir, "pdfium.dll"));
        bool hasOnnx = File.Exists(System.IO.Path.Combine(baseDir, "Microsoft.ML.OnnxRuntime.dll"));
        bool hasOcr = Directory.Exists(System.IO.Path.Combine(baseDir, "OCR")) || Directory.Exists(System.IO.Path.Combine(baseDir, "models"));
        bool online = aiOrchestrator != null && aiOrchestrator.ShouldUseOnline();
        string aiDetail = online ? ("在线 · " + settings.ProviderPreset + " / " + settings.Model) : "离线中文意图引擎（零配置就绪）";
        bool hasExtDir = Directory.Exists(GetExternalPluginDir());

        body.Children.Add(BuildEnvRow("PDFium 矢量引擎", hasPdf, hasPdf ? "pdfium.dll 就绪" : "缺少 pdfium.dll"));
        body.Children.Add(BuildEnvRow("ONNX Runtime 推理库", hasOnnx, hasOnnx ? "Microsoft.ML.OnnxRuntime.dll 就绪" : "缺少 ONNX Runtime"));
        body.Children.Add(BuildEnvRow("PP-OCRv4 本地文字识别", hasOcr, hasOcr ? "本地 OCR 模型目录已就绪" : "未检测到 OCR 目录（可选）"));
        body.Children.Add(BuildEnvRow("AI 调度引擎", true, aiDetail));
        body.Children.Add(BuildEnvRow("外部插件目录", hasExtDir, hasExtDir ? "Plugins 目录已就绪" : "尚未创建 Plugins 目录"));

        diagText.AppendLine("- PDFium: " + (hasPdf ? "OK" : "Missing"));
        diagText.AppendLine("- ONNX Runtime: " + (hasOnnx ? "OK" : "Missing"));
        diagText.AppendLine("- OCR: " + (hasOcr ? "OK" : "Optional/Missing"));
        diagText.AppendLine("- AI Engine: " + aiDetail);

        var repTitle = new TextBlock { Text = "插件加载报告", FontSize = 12.5, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 12, 0, 6) };
        repTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        body.Children.Add(repTitle);

        if (pluginManager != null && pluginManager.LoadReports.Count > 0)
        {
            for (int i = 0; i < pluginManager.LoadReports.Count; i++)
            {
                var rep = pluginManager.LoadReports[i];
                string label = (string.IsNullOrEmpty(rep.PluginName) ? rep.Source : rep.PluginName) + (rep.IsExternal ? " · 外部" : " · 内置");
                string detail = rep.Loaded
                    ? ("已加载 (" + rep.Key + ")" + (string.IsNullOrEmpty(rep.Warning) ? "" : " · " + rep.Warning))
                    : ("隔离异常：" + rep.Error);
                body.Children.Add(BuildEnvRow(label, rep.Loaded, detail));
                diagText.AppendLine("- Plugin " + label + ": " + detail);
            }
        }

        scroll.Content = body;
        Grid.SetRow(scroll, 1);
        rootGrid.Children.Add(scroll);

        var footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(14, 10, 14, 10) };
        footer.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");
        var fg = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        string capturedDiag = diagText.ToString();
        var copyBtn = MakeShellSubtleButton("复制诊断", "IconGeoCopy", delegate
        {
            try
            {
                Clipboard.SetText(capturedDiag);
                UiFeedback.ToastSuccess("已复制诊断详情", win);
            }
            catch { }
        });
        copyBtn.Margin = new Thickness(0, 0, 8, 0);
        fg.Children.Add(copyBtn);

        var openExt = MakeShellSubtleButton("插件目录", "IconGeoExt", delegate { OpenExternalPluginsFolder(); });
        openExt.Margin = new Thickness(0, 0, 8, 0);
        fg.Children.Add(openExt);

        var okClose = new Button { Content = "关闭", Padding = new Thickness(16, 0, 16, 0) };
        ApplyShellStyle(okClose, "PrimaryButtonCompact");
        okClose.Click += delegate { CloseEnvCheckOverlay(); };
        fg.Children.Add(okClose);
        footer.Child = fg;
        Grid.SetRow(footer, 2);
        rootGrid.Children.Add(footer);

        host.Content = rootGrid;
    }

    Border BuildEnvRow(string name, bool ok, string detail)
    {
        var row = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 6)
        };
        row.SetResourceReference(Border.BackgroundProperty, "HoverBg");

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, ok ? "SuccessBrush" : "WarningBrush");
        g.Children.Add(dot);

        var st = new StackPanel();
        var t = new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeights.Medium };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        st.Children.Add(t);
        var sub = new TextBlock { Text = detail ?? "", FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        st.Children.Add(sub);
        Grid.SetColumn(st, 1);
        g.Children.Add(st);
        row.Child = g;
        return row;
    }

    Button MakeShellSubtleButton(string label, string iconGeoKey, Action onClick)
    {
        var btn = new Button { Cursor = Cursors.Hand };
        ApplyShellStyle(btn, "SecondaryButtonCompact");
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrEmpty(iconGeoKey))
        {
            var icon = UiTheme.BuildStrokeIcon(iconGeoKey, 13, "IconDefaultBrush");
            icon.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(icon);
        }
        row.Children.Add(new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        btn.Content = row;
        btn.Click += delegate { if (onClick != null) onClick(); };
        return btn;
    }

    string GetExternalPluginDir()
    {
        if (pluginManager != null && !string.IsNullOrWhiteSpace(pluginManager.ExternalPluginDirectory))
            return pluginManager.ExternalPluginDirectory;
        return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");
    }

    void OpenExternalPluginsFolder()
    {
        try
        {
            string dir = GetExternalPluginDir();
            Directory.CreateDirectory(dir);
            Launch(dir);
        }
        catch (Exception ex)
        {
            UiFeedback.Alert(win, "打开插件目录失败", ex.Message, ToastLevel.Error, "知道了");
        }
    }

    static void ApplyShellStyle(FrameworkElement el, string styleKey)
    {
        if (el == null || string.IsNullOrEmpty(styleKey)) return;
        Style st = UiTheme.StyleOf(styleKey);
        if (st != null) el.Style = st;
    }

    // ==================== Chrome Icons, Responsive Layout & Status ====================

    void PopulateChromeIcons()
    {
        SetButtonIcon("NewTabBtn", "IconGeoPlus", 14, "新建任务标签", "Ctrl+T", "IconDefaultBrush");
        SetButtonIcon("CmdPaletteBtn", "IconGeoSearch", 15, "搜索工具或命令", "Ctrl+K", "IconDefaultBrush");
        UpdateLayoutDirectionChrome(IsMirroredLayout);
        SetButtonIcon("SidebarOverlayCloseBtn", "IconGeoClose", 12, "关闭导航浮层", "Esc", "IconDefaultBrush");

        string themeIconKey = UiTheme.IsDark ? "IconGeoSun" : "IconGeoMoon";
        string themeTip = UiTheme.IsDark ? "切换为亮色风格" : "切换为暗色风格";

        SetSlotStrokeIcon("PaletteSearchIconSlot", "IconGeoSearch", 15, "IconDefaultBrush");
        SetSlotStrokeIcon("PluginFilterIconSlot", "IconGeoSearch", 12, "IconMutedBrush");
        SetSlotStrokeIcon("SidebarOverlayFilterIconSlot", "IconGeoSearch", 13, "IconMutedBrush");
        SetSlotStrokeIcon("OverlayThemeIconSlot", themeIconKey, 16, "IconDefaultBrush");
        SetSlotStrokeIcon("OverlayHelpIconSlot", "IconGeoHelp", 16, "IconDefaultBrush");
        SetSlotStrokeIcon("OverlaySettingsIconSlot", "IconGeoSettings", 16, "IconDefaultBrush");

        var overlayThemeLbl = Get<TextBlock>("OverlayThemeLabel");
        if (overlayThemeLbl != null) overlayThemeLbl.Text = themeTip;

        SetSlotStrokeIcon("NavThemeIconSlot", themeIconKey, 18, "IconDefaultBrush");
        SetSlotStrokeIcon("NavHelpIconSlot", "IconGeoHelp", 18, "IconDefaultBrush");
        SetSlotStrokeIcon("NavSettingsIconSlot", "IconGeoSettings", 18, "IconDefaultBrush");

        var themeBtn = Get<Button>("NavThemeBtn");
        if (themeBtn != null)
        {
            themeBtn.ToolTip = UiFeedback.BuildShortcutTooltip(themeTip, null, "一键切换亮色 / 暗色界面");
            AutomationProperties.SetName(themeBtn, themeTip);
        }
        var navThemeLbl = Get<TextBlock>("NavThemeLabel");
        if (navThemeLbl != null) navThemeLbl.Text = UiTheme.IsDark ? "亮色风格" : "暗色风格";

        var helpBtn = Get<Button>("NavHelpBtn");
        if (helpBtn != null)
        {
            helpBtn.ToolTip = UiFeedback.BuildShortcutTooltip("帮助中心", "F1", null);
            AutomationProperties.SetName(helpBtn, "帮助中心 (F1)");
        }
        var settingsBtn = Get<Button>("NavSettingsBtn");
        if (settingsBtn != null)
        {
            settingsBtn.ToolTip = UiFeedback.BuildShortcutTooltip("设置", "Ctrl+,", null);
            AutomationProperties.SetName(settingsBtn, "设置 (Ctrl+,)");
        }

        SetButtonIcon("Min", "IconGeoWinMin", 13.5, "最小化", null, "IconDefaultBrush");
        UpdateMaxWindowIcon();
        SetButtonIcon("Close", "IconGeoWinClose", 13.5, "关闭窗口", null, "IconDefaultBrush");
    }

    void UpdateMaxWindowIcon()
    {
        bool maximized = (win != null && win.WindowState == WindowState.Maximized);
        string geo = maximized ? "IconGeoWinRestore" : "IconGeoWinMax";
        SetButtonIcon("Max", geo, 13.5, maximized ? "还原窗口" : "最大化", null, "IconDefaultBrush");
    }

    void SetButtonIcon(string name, string geoKey, double size, string accName, string shortcut, string brushKey)
    {
        var btn = Get<Button>(name);
        if (btn != null) UiTheme.ConfigureIconButton(btn, geoKey, size, accName, shortcut, brushKey);
    }

    void SetSlotStrokeIcon(string name, string geoKey, double size, string brushKey)
    {
        var slot = Get<Border>(name);
        if (slot != null) slot.Child = UiTheme.BuildStrokeIcon(geoKey, size, brushKey);
    }

    double GetCurrentWindowWidth()
    {
        if (win == null) return 360.0;
        if (win.ActualWidth > 1.0) return win.ActualWidth;
        if (!double.IsNaN(win.Width) && win.Width > 1.0) return win.Width;
        return IsCompactMode ? 360.0 : 1240.0;
    }

    void UpdateResponsiveChrome()
    {
        // Never mutate mainHwnd layout before Stage 1 cloaks it during a freeze-frame bridge transition
        if (isMirroredLayoutAnimating)
            return;
        if (shellLayout != null && shellLayout.IsTransitioning && !shellLayout.IsApplyingBounds)
            return;

        double w = GetEffectiveWindowWidth();

        // 1. Clamp Ctrl+K Palette & EnvCheck overlays to Window width - 32 DIP
        double clampedPaletteW = Math.Min(560.0, Math.Max(260.0, w - 32.0));
        var paletteCard = Get<Border>("PaletteCard");
        if (paletteCard != null) paletteCard.Width = clampedPaletteW;

        double clampedEnvW = Math.Min(540.0, Math.Max(260.0, w - 32.0));
        var envCard = Get<Border>("EnvCheckCard");
        if (envCard != null) envCard.Width = clampedEnvW;

        var overlayCard = Get<Border>("SidebarOverlayCard");
        if (overlayCard != null)
        {
            if (IsCompactMode)
                overlayCard.Width = Math.Max(220.0, w - 48.0 - 20.0);
            else
                overlayCard.Width = Math.Min(248.0, Math.Max(200.0, w - 72.0));
        }

        // 2. Keep Workspace drawer AI dock & sidebar responsive
        if (!IsCompactMode)
        {
            ApplyWorkspaceDrawerColumns();
        }
        NotifyAiPanelWideChangedIfNeeded();

        bool shouldBeExpanded = CanDockExpandedSidebar() && !sidebarCollapsed;
        if (shouldBeExpanded != isSidebarVisuallyExpanded)
        {
            ApplySidebarLayout(false);
        }

        // 3. Workspace TopBar overflow: hide app brand name FIRST, then scroll tabs while keeping drag space
        if (!IsCompactMode)
        {
            var brand = Get<TextBlock>("AppBrandTitle");
            var tabScroll = Get<ScrollViewer>("TopTabScroll");
            var tabStrip = Get<StackPanel>("TopTabStrip");
            int tabCount = tabSplitHost != null ? tabSplitHost.Tabs.Count : 0;

            double estimatedTabsW = 0.0;
            if (tabStrip != null)
            {
                tabStrip.Measure(new Size(double.PositiveInfinity, 42.0));
                estimatedTabsW = tabStrip.DesiredSize.Width;
            }

            double rightToolsW = 198.0;
            double brandW = 104.0;
            double newTabAndDragW = 86.0;
            double availWithBrand = Math.Max(120.0, w - brandW - rightToolsW - newTabAndDragW);
            bool hideBrand = (tabCount >= 2 && estimatedTabsW > availWithBrand) || w < 560.0;

            if (brand != null)
                brand.Visibility = hideBrand ? Visibility.Collapsed : Visibility.Visible;

            if (tabScroll != null)
            {
                double maxScrollW = Math.Max(120.0, w - (hideBrand ? 16.0 : brandW) - rightToolsW - newTabAndDragW);
                tabScroll.MaxWidth = maxScrollW;
            }
        }
        else
        {
            var brand = Get<TextBlock>("AppBrandTitle");
            if (brand != null) brand.Visibility = Visibility.Visible;
        }

        // 4. Keep Top-Center toast host cleanly below 42px TitleBar and clear of the active edge icon rail
        SyncToastHostMargin(IsMirroredLayout);
    }

    void UpdateWindowTitle()
    {
        if (win == null) return;
        string subTitle = IsCompactMode
            ? "AI 助手"
            : ((tabSplitHost != null && tabSplitHost.ActiveTab != null) ? tabSplitHost.ActiveTab.Title : "工作区");
        string title = ToolboxIdentity.DisplayTitle + "  ·  " + subTitle + (sessions.Count > 1 ? "  ·  窗口 " + serialId : "");
        if (win.Title != title) win.Title = title;
    }

    public void ToggleTheme()
    {
        bool next = !UiTheme.IsDark;
        if (settings != null)
        {
            bool allowSave = !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults;
            settings.ApplyAppearanceOption(next ? SettingsStore.ThemeDark : SettingsStore.ThemeLight, null, allowSave);
        }
        UiTheme.ApplyTheme(next);
    }

    public void SetGlobalOutputRoot(string newRoot, bool saveSettings)
    {
        if (string.IsNullOrWhiteSpace(newRoot)) return;
        root = newRoot.Trim();
        if (pluginManager != null)
        {
            var all = pluginManager.ActiveSessions;
            for (int i = 0; i < all.Count; i++)
            {
                try { all[i].OutputRoot = root; } catch { }
            }
        }
        if (saveSettings && settings != null && !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults)
        {
            settings.DefaultOutputRoot = root;
            try { settings.Save(); } catch { }
        }
    }

    void NotifyTopStatus(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        win.Dispatcher.BeginInvoke(new Action(delegate
        {
            transientStatus = message;
            transientStatusUntil = DateTime.Now.AddSeconds(4);
            RefreshWork();
        }));
    }

    string FindBusyTaskId()
    {
        if (pluginManager != null)
        {
            var all = pluginManager.ActiveSessions;
            for (int i = 0; i < all.Count; i++)
                if (all[i].IsBusy) return all[i].TaskId;
        }
        if ((aiOrchestrator != null && aiOrchestrator.IsBusy) || IsAiTurnActive) return "home";
        return null;
    }

    void RefreshWork()
    {
        string firstBusyName = null;
        workingFocusTaskId = null;

        if (pluginManager != null)
        {
            var allSessions = pluginManager.ActiveSessions;
            for (int i = 0; i < allSessions.Count; i++)
            {
                if (allSessions[i].IsBusy)
                {
                    workingFocusTaskId = allSessions[i].TaskId;
                    firstBusyName = allSessions[i].Title + " 运行中";
                    break;
                }
            }

            for (int i = 0; i < navItems.Count; i++)
            {
                var item = navItems[i];
                if (item.Plugin == null) continue;
                var pluginSessions = pluginManager.GetSessionsByPlugin(item.Key);
                bool isBusy = pluginSessions.Any(s => s.IsBusy);
                int openCount = pluginSessions.Count;
                string display = isBusy ? "运行中…" : (openCount > 1 ? openCount + " 个任务" : "");

                if (item.RunningDot != null)
                    item.RunningDot.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;

                if (item.BadgeText != null)
                {
                    item.BadgeText.Text = display;
                    item.BadgeText.Visibility = !string.IsNullOrEmpty(display) && isSidebarVisuallyExpanded ? Visibility.Visible : Visibility.Collapsed;
                    item.BadgeText.SetResourceReference(TextBlock.ForegroundProperty, isBusy ? "SuccessBrush" : "TextMutedBrush");
                }
            }
        }

        bool aiBusy = (aiOrchestrator != null && aiOrchestrator.IsBusy) || IsAiTurnActive;
        if (homeNavItem != null && homeNavItem.RunningDot != null)
            homeNavItem.RunningDot.Visibility = aiBusy ? Visibility.Visible : Visibility.Collapsed;

        var pill = Get<Button>("TopStatusPill");
        var pillText = Get<TextBlock>("TopStatusText");
        if (pill != null && pillText != null)
        {
            if (!string.IsNullOrEmpty(firstBusyName))
            {
                pillText.Text = firstBusyName;
                pill.Visibility = Visibility.Visible;
            }
            else if (!string.IsNullOrEmpty(transientStatus) && DateTime.Now < transientStatusUntil)
            {
                pillText.Text = transientStatus;
                pill.Visibility = Visibility.Visible;
            }
            else
            {
                pill.Visibility = Visibility.Collapsed;
            }
        }
    }

    string ResolvePluginDisplayName(string key)
    {
        if (string.Equals(key, "home", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, "ai", StringComparison.OrdinalIgnoreCase))
            return "AI 助手";
        if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase)) return "帮助中心";
        var p = pluginManager != null ? pluginManager.Get(key) : null;
        return p != null ? p.Descriptor.Name : (key ?? "");
    }

    string ResolvePluginIconGeoKey(string key)
    {
        if (string.Equals(key, "home", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, "ai", StringComparison.OrdinalIgnoreCase))
            return "IconGeoAi";
        if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase)) return "IconGeoHelp";
        var p = pluginManager != null ? pluginManager.Get(key) : null;
        return p != null ? p.Descriptor.GetEffectiveIconGeoKey() : "IconGeoExt";
    }

    bool IsOverlayVisible(string name)
    {
        var el = Get<UIElement>(name);
        return el != null && el.Visibility == Visibility.Visible;
    }

    // Programmatic helper preserved for legacy test compatibility
    public Studio OpenAnother(string key)
    {
        var other = new Studio();
        other.SelectPage(string.IsNullOrWhiteSpace(key) ? "home" : key);
        var a = SystemParameters.WorkArea;
        other.win.WindowStartupLocation = WindowStartupLocation.Manual;
        other.win.Left = Math.Max(a.Left, Math.Min(win.Left + 32, a.Right - other.win.Width));
        other.win.Top = Math.Max(a.Top, Math.Min(win.Top + 28, a.Bottom - other.win.Height));
        other.win.Show();
        other.win.Activate();
        foreach (var frame in sessions) frame.RefreshWork();
        return other;
    }

    // ==================== Serial & Proof Bridge Resolvers ====================

    SerialTool.Studio ResolveActiveSerialStudio()
    {
        var active = ActiveSession;
        if (active != null && string.Equals(active.PluginKey, "sn", StringComparison.OrdinalIgnoreCase))
        {
            var s = TryExtractSerialStudio(active);
            if (s != null) { serial = s; return s; }
        }
        if (pluginManager != null)
        {
            var recent = pluginManager.GetMostRecentSession("sn");
            var s = TryExtractSerialStudio(recent);
            if (s != null) { serial = s; return s; }
        }
        return serial;
    }

    SerialTool.Studio ResolveOrCreateSerialStudio()
    {
        var existing = ResolveActiveSerialStudio();
        if (existing != null) return existing;
        var created = OpenOrFocusTool("sn");
        var s = TryExtractSerialStudio(created);
        if (s != null) { serial = s; return s; }
        if (serial == null) serial = new SerialTool.Studio(win, root);
        return serial;
    }

    ProofPanel ResolveActiveProofPanel()
    {
        var active = ActiveSession;
        if (active != null && string.Equals(active.PluginKey, "proof", StringComparison.OrdinalIgnoreCase))
        {
            var p = TryExtractProofPanel(active);
            if (p != null) { proof = p; return p; }
        }
        if (pluginManager != null)
        {
            var recent = pluginManager.GetMostRecentSession("proof");
            var p = TryExtractProofPanel(recent);
            if (p != null) { proof = p; return p; }
        }
        return proof;
    }

    ProofPanel ResolveOrCreateProofPanel()
    {
        var existing = ResolveActiveProofPanel();
        if (existing != null) return existing;
        var created = OpenOrFocusTool("proof");
        var p = TryExtractProofPanel(created);
        if (p != null) { proof = p; return p; }
        if (proof == null) proof = new ProofPanel(win, root, Launch);
        return proof;
    }

    void SyncSerialAndProofBridge(IToolTaskSession session)
    {
        if (session == null) return;
        var s = TryExtractSerialStudio(session);
        if (s != null) serial = s;
        var p = TryExtractProofPanel(session);
        if (p != null) proof = p;
    }

    static Control FindFieldControl(FrameworkElement rootEl, string fieldKey)
    {
        if (rootEl == null || string.IsNullOrWhiteSpace(fieldKey)) return null;
        string[] candidates = new string[]
        {
            fieldKey,
            char.ToUpperInvariant(fieldKey[0]) + fieldKey.Substring(1)
        };
        for (int i = 0; i < candidates.Length; i++)
        {
            var found = rootEl.FindName(candidates[i]) as Control;
            if (found != null) return found;
        }
        return null;
    }

    static SerialTool.Studio TryExtractSerialStudio(IToolTaskSession session)
    {
        if (session == null) return null;
        var st = session as SerialTool.SerialTaskSession;
        if (st != null) return st.Studio;
        var prop = session.GetType().GetProperty("Studio", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null && typeof(SerialTool.Studio).IsAssignableFrom(prop.PropertyType))
            return prop.GetValue(session, null) as SerialTool.Studio;
        return null;
    }

    static ProofPanel TryExtractProofPanel(IToolTaskSession session)
    {
        if (session == null) return null;
        var pt = session as ProofTaskSession;
        if (pt != null) return pt.Panel;
        var prop = session.GetType().GetProperty("Panel", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null && typeof(ProofPanel).IsAssignableFrom(prop.PropertyType))
            return prop.GetValue(session, null) as ProofPanel;
        return null;
    }

    // ==================== AI Live Workspace Vision & Full Software Control ====================

    T RunOnShellUi<T>(Func<T> func)
    {
        if (win != null && win.Dispatcher != null && !win.Dispatcher.CheckAccess())
            return win.Dispatcher.Invoke(func);
        return func();
    }

    void RunOnShellUi(Action action)
    {
        if (win != null && win.Dispatcher != null && !win.Dispatcher.CheckAccess())
        {
            win.Dispatcher.Invoke(action);
            return;
        }
        action();
    }

    public void SetThemeMode(string themeMode)
    {
        RunOnShellUi(delegate
        {
            string m = (themeMode ?? "toggle").Trim().ToLowerInvariant();
            if (m == "toggle" || m == "switch" || m == "切换")
            {
                ToggleTheme();
                return;
            }
            bool wantDark = (m == "dark" || m == "深色" || m == "暗色" || m == "夜间");
            bool wantLight = (m == "light" || m == "浅色" || m == "亮色" || m == "日间");
            if (!wantDark && !wantLight)
            {
                ToggleTheme();
                return;
            }
            if (UiTheme.IsDark != wantDark)
            {
                if (settings != null)
                {
                    bool allowSave = !settings.HasLoadError && !settings.MigrationFailed && !settings.IsUsingFallbackDefaults;
                    settings.ApplyAppearanceOption(wantDark ? SettingsStore.ThemeDark : SettingsStore.ThemeLight, null, allowSave);
                }
                UiTheme.ApplyTheme(wantDark);
            }
        });
    }

    public Dictionary<string, object> ManageWorkspaceTabs(string action, string pluginKey, string taskId)
    {
        return RunOnShellUi(delegate
        {
            string act = (action ?? "list").Trim().ToLowerInvariant();
            string pKey = (pluginKey ?? "").Trim();
            string tId = (taskId ?? "").Trim();

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["action"] = act;
            res["success"] = true;
            string message = "";

            if (act == "expand" || act == "open_drawer")
            {
                if (!string.IsNullOrEmpty(pKey))
                {
                    IToolTaskSession opened = OpenOrFocusTool(pKey);
                    message = opened != null ? ("已展开并聚焦「" + opened.Title + "」。") : ("未找到插件：" + pKey);
                    res["success"] = opened != null;
                }
                else if (tabSplitHost != null && tabSplitHost.Tabs.Count > 0)
                {
                    EnterWorkspaceView(true);
                    message = "已展开工具工作区。";
                }
                else
                {
                    IToolTaskSession opened = OpenOrFocusTool("dieline");
                    message = opened != null ? "已展开工作区并打开「包装刀线」。" : "当前无已打开的工具标签。";
                }
            }
            else if (act == "collapse" || act == "compact" || act == "home")
            {
                SelectPage("home");
                message = IsMirroredLayout
                    ? "已收起工具抽屉，返回左侧 AI 窄窗（所有已打开任务均保留）。"
                    : "已收起工具抽屉，返回右侧 AI 窄窗（所有已打开任务均保留）。";
            }
            else if (act == "new" || act == "create")
            {
                string keyToCreate = pKey;
                if (string.IsNullOrEmpty(keyToCreate) && ActiveSession != null)
                    keyToCreate = ActiveSession.PluginKey;
                if (string.IsNullOrEmpty(keyToCreate))
                    keyToCreate = "dieline";
                IToolTaskSession created = CreateNewTask(keyToCreate, null);
                if (created != null)
                {
                    res["taskId"] = created.TaskId;
                    res["pluginKey"] = created.PluginKey;
                    message = "已新建独立标签页「" + created.Title + "」。";
                }
                else
                {
                    res["success"] = false;
                    message = "无法新建标签页，未找到插件：" + keyToCreate;
                }
            }
            else if (act == "switch" || act == "focus" || act == "activate")
            {
                bool ok = false;
                if (!string.IsNullOrEmpty(tId))
                {
                    ok = ActivateTaskById(tId);
                    message = ok ? ("已切换到任务标签 " + tId + "。") : ("未找到指定的任务标签：" + tId);
                }
                else if (!string.IsNullOrEmpty(pKey))
                {
                    if (string.Equals(pKey, "home", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(pKey, "ai", StringComparison.OrdinalIgnoreCase))
                    {
                        SelectPage("home");
                        ok = true;
                        message = "已返回 AI 伴随窄窗。";
                    }
                    else
                    {
                        IToolTaskSession focusedSess = OpenOrFocusTool(pKey);
                        ok = focusedSess != null;
                        message = ok ? ("已切换到「" + focusedSess.Title + "」。") : ("未找到插件：" + pKey);
                    }
                }
                else
                {
                    res["success"] = false;
                    message = "切换标签页需要提供 taskId 或 pluginKey。";
                }
                res["success"] = ok;
            }
            else if (act == "close")
            {
                string closeId = tId;
                if (string.IsNullOrEmpty(closeId) && tabSplitHost != null && tabSplitHost.ActiveTab != null)
                    closeId = tabSplitHost.ActiveTab.Id;
                if (string.IsNullOrEmpty(closeId))
                {
                    res["success"] = false;
                    message = "当前没有可关闭的活动标签页。";
                }
                else
                {
                    TabItemModel targetTab = tabSplitHost != null ? tabSplitHost.FindTab(closeId) : null;
                    string closedTitle = targetTab != null ? targetTab.Title : closeId;
                    CloseTask(closeId);
                    message = "已关闭标签页「" + closedTitle + "」。";
                }
            }
            else
            {
                message = "已读取当前工作区标签列表。";
            }

            res["message"] = message;
            res["windowMode"] = IsCompactMode ? "compact" : "workspace";
            res["activePluginKey"] = IsCompactMode ? "home" : (current ?? "home");
            res["activeTaskId"] = ActiveSession != null ? ActiveSession.TaskId : "";
            res["openTabs"] = CollectOpenTabsSnapshot();
            return res;
        });
    }

    List<object> CollectOpenTabsSnapshot()
    {
        List<object> tabs = new List<object>();
        if (tabSplitHost == null) return tabs;
        string activeId = tabSplitHost.ActiveTab != null ? tabSplitHost.ActiveTab.Id : "";
        IList<TabItemModel> list = tabSplitHost.Tabs;
        for (int i = 0; i < list.Count; i++)
        {
            TabItemModel t = list[i];
            if (t == null) continue;
            IToolTaskSession s = t.Tag as IToolTaskSession;
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["taskId"] = t.Id ?? "";
            row["pluginKey"] = t.PluginKey ?? "";
            row["title"] = t.Title ?? "";
            row["subtitle"] = t.Subtitle ?? "";
            row["isActive"] = !IsCompactMode && string.Equals(t.Id, activeId, StringComparison.OrdinalIgnoreCase);
            row["isBusy"] = s != null ? s.IsBusy : t.IsBusy;
            row["status"] = s != null ? (s.StatusText ?? "") : (t.IsBusy ? "运行中" : "就绪");
            tabs.Add(row);
        }
        return tabs;
    }

    public Dictionary<string, object> CaptureLiveWorkspaceState()
    {
        return RunOnShellUi(delegate
        {
            Dictionary<string, object> state = new Dictionary<string, object>();
            state["visionEnabled"] = settings == null || settings.AiAllowWorkspaceVision;
            state["theme"] = UiTheme.IsDark ? "dark" : "light";
            state["themeName"] = UiTheme.IsDark ? "深色" : "浅色";
            state["windowMode"] = IsCompactMode ? "compact" : "workspace";
            state["dockSide"] = IsMirroredLayout ? "left" : "right";
            state["windowModeName"] = IsCompactMode
                ? (IsMirroredLayout ? "左侧 AI 窄窗" : "右侧 AI 窄窗")
                : "工具工作区展开";

            double w = win != null && win.ActualWidth > 1 ? win.ActualWidth : (win != null ? win.Width : 360.0);
            double h = win != null && win.ActualHeight > 1 ? win.ActualHeight : (win != null ? win.Height : 720.0);
            state["windowSize"] = Math.Round(w).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "x" + Math.Round(h).ToString(System.Globalization.CultureInfo.InvariantCulture);

            IToolTaskSession active = IsCompactMode ? null : ActiveSession;
            string activeKey = IsCompactMode ? "home" : (active != null ? active.PluginKey : (current ?? "home"));
            state["activePluginKey"] = activeKey;
            state["activePluginName"] = ResolvePluginDisplayName(activeKey);
            state["activeTaskId"] = active != null ? active.TaskId : "";
            state["outputRoot"] = root ?? "";
            state["openTabs"] = CollectOpenTabsSnapshot();

            Dictionary<string, object> toolState = null;
            if (active != null)
            {
                toolState = CaptureSessionLiveUiSnapshot(active);
            }
            else if (IsCompactMode && tabSplitHost != null && tabSplitHost.ActiveTab != null)
            {
                IToolTaskSession lastSess = tabSplitHost.ActiveTab.Tag as IToolTaskSession;
                if (lastSess != null)
                {
                    toolState = CaptureSessionLiveUiSnapshot(lastSess);
                    if (toolState != null)
                        toolState["hiddenInCollapsedDrawer"] = true;
                }
            }

            if (toolState != null)
                state["activeToolState"] = toolState;

            return state;
        });
    }

    Dictionary<string, object> CaptureSessionLiveUiSnapshot(IToolTaskSession session)
    {
        if (session == null) return null;

        try
        {
            ExtractorSession ext = session as ExtractorSession;
            if (ext != null)
                return ext.BuildLiveUiSnapshot();

            ProofTaskSession proofSess = session as ProofTaskSession;
            if (proofSess != null)
                return proofSess.BuildLiveUiSnapshot();

            SerialTool.Studio serStudio = TryExtractSerialStudio(session);
            if (serStudio != null)
                return BuildSerialLiveUiSnapshot(session, serStudio);

            // Dynamic hook for DielineSession.BuildLiveUiSnapshot() (and any future V2 plugins exposing it)
            MethodInfo liveMethod = session.GetType().GetMethod("BuildLiveUiSnapshot", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            if (liveMethod != null && typeof(Dictionary<string, object>).IsAssignableFrom(liveMethod.ReturnType))
            {
                Dictionary<string, object> custom = liveMethod.Invoke(session, null) as Dictionary<string, object>;
                if (custom != null)
                {
                    if (!custom.ContainsKey("pluginKey") && !string.IsNullOrEmpty(session.PluginKey))
                        custom["pluginKey"] = session.PluginKey;
                    if (!custom.ContainsKey("taskId") && !string.IsNullOrEmpty(session.TaskId))
                        custom["taskId"] = session.TaskId;
                    return custom;
                }
            }
        }
        catch
        {
        }

        TaskStateSnapshot snap = session.GetSnapshot();
        Dictionary<string, object> fallback = new Dictionary<string, object>();
        fallback["pluginKey"] = session.PluginKey ?? "";
        fallback["taskId"] = session.TaskId ?? "";
        fallback["title"] = session.Title ?? "";
        fallback["subtitle"] = session.Subtitle ?? "";
        fallback["status"] = session.StatusText ?? "";
        fallback["isBusy"] = session.IsBusy;
        fallback["outputRoot"] = session.OutputRoot ?? "";
        fallback["lastOutputDir"] = session.LastOutputDir ?? "";
        if (snap != null && snap.CustomData != null)
        {
            foreach (KeyValuePair<string, object> kv in snap.CustomData)
                fallback[kv.Key] = kv.Value;
        }
        return fallback;
    }

    static Dictionary<string, object> BuildSerialLiveUiSnapshot(IToolTaskSession session, SerialTool.Studio s)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["pluginKey"] = "sn";
        d["taskId"] = session != null ? session.TaskId : "";
        d["isBusy"] = s.Busy;
        d["canExecute"] = s.CanExecute;
        d["viewMode"] = s.IsSingleCodeView ? "单码" : "整版";
        d["viewModeKey"] = s.IsSingleCodeView ? "single" : "sheet";
        d["activeParamTab"] = s.ActiveParamTab ?? "";
        d["zoom"] = Math.Round(s.PreviewZoom, 2);
        d["currentPage"] = s.CurrentPage + 1;
        d["currentPageQuantity"] = s.CurrentPageQuantity;
        d["status"] = s.LastStatus ?? "";
        d["hint"] = s.LastHint ?? "";
        d["outputRoot"] = s.OutputRoot ?? "";
        d["lastOutputDir"] = s.LastOutputDir ?? "";

        SerialTool.Job j = s.Current;
        if (j != null)
        {
            d["format"] = j.Format;
            d["formatName"] = (j.Format >= 0 && j.Format < SerialTool.Job.Names.Length) ? SerialTool.Job.Names[j.Format] : "";
            d["model"] = j.Model ?? "";
            d["month"] = j.Month ?? "";
            d["color"] = j.Color ?? "";
            d["start"] = j.Start;
            d["count"] = j.Count;
            d["digits"] = j.Digits;
            d["perBox"] = j.PerBox;
            d["columns"] = j.Columns;
            d["width"] = j.Width;
            d["height"] = j.Height;
            d["cut"] = j.Cut;
            d["cutName"] = j.Cut == 1 ? "单码刀线" : (j.Cut == 2 ? "整版刀线" : "无刀线");
            try
            {
                d["firstCode"] = j.Code(0);
                d["lastCode"] = j.Code(j.Count - 1);
                d["boxes"] = j.Boxes;
                d["pages"] = j.Pages;
                d["pageW"] = SerialTool.Job.F(j.PageW);
                d["pageH"] = SerialTool.Job.F(j.PageH);
            }
            catch { }
        }
        return d;
    }

    public string FormatLiveWorkspaceContextForPrompt()
    {
        if (settings != null && !settings.AiAllowWorkspaceVision)
            return "";

        Dictionary<string, object> state = CaptureLiveWorkspaceState();
        if (state == null)
            return "";

        StringBuilder sb = new StringBuilder();
        string modeName = DictStr(state, "windowModeName");
        string themeName = DictStr(state, "themeName");
        string winSize = DictStr(state, "windowSize");
        sb.Append("【当前软件实时界面】窗口：").Append(modeName)
            .Append(" / ").Append(themeName).Append("主题 / ").Append(winSize);

        List<object> tabs = state.ContainsKey("openTabs") ? state["openTabs"] as List<object> : null;
        if (tabs != null && tabs.Count > 0)
        {
            sb.Append(" · 已开标签(").Append(tabs.Count).Append(")：");
            for (int i = 0; i < Math.Min(6, tabs.Count); i++)
            {
                Dictionary<string, object> row = tabs[i] as Dictionary<string, object>;
                if (row == null) continue;
                if (i > 0) sb.Append("、");
                if (DictBool(row, "isActive")) sb.Append("[当前]");
                sb.Append(DictStr(row, "title"));
                string sub = DictStr(row, "subtitle");
                if (!string.IsNullOrWhiteSpace(sub))
                    sb.Append("(").Append(TruncateCtx(sub, 28)).Append(")");
            }
        }
        else
        {
            sb.Append(" · 尚未打开任何工具标签");
        }

        Dictionary<string, object> tool = state.ContainsKey("activeToolState")
            ? state["activeToolState"] as Dictionary<string, object>
            : null;
        if (tool != null)
        {
            string pKey = DictStr(tool, "pluginKey").ToLowerInvariant();
            bool hidden = DictBool(tool, "hiddenInCollapsedDrawer");
            sb.AppendLine();
            if (hidden)
                sb.Append("最近后台工具（抽屉当前已收起）：");
            else
                sb.Append("当前聚焦工具详情：");

            if (pKey == "dieline")
            {
                string code = DictStr(tool, "boxCode");
                string name = DictStr(tool, "boxName");
                sb.Append("包装刀线 ").Append(code).Append(" ").Append(name)
                    .Append(" · 尺寸 ").Append(DictStr(tool, "length")).Append("×").Append(DictStr(tool, "width"));
                string hStr = DictStr(tool, "height");
                if (!string.IsNullOrEmpty(hStr)) sb.Append("×").Append(hStr);
                sb.Append(" mm");
                string mat = DictStr(tool, "material");
                string board = DictStr(tool, "board");
                if (string.IsNullOrEmpty(board)) board = DictStr(tool, "thickness");
                sb.Append(" · 纸厚 ").Append(board).Append("mm");
                if (!string.IsNullOrEmpty(mat)) sb.Append("(").Append(mat).Append(")");

                if (tool.ContainsKey("enableRelief"))
                {
                    bool reliefOn = DictBool(tool, "enableRelief");
                    string rg = DictStr(tool, "effectiveReliefGap");
                    if (string.IsNullOrEmpty(rg)) rg = DictStr(tool, "reliefGap");
                    sb.Append(" · 水口:").Append(reliefOn ? ("开(" + (string.IsNullOrEmpty(rg) ? "自动" : rg + "mm") + ")") : "关");
                }
                if (tool.ContainsKey("effectiveSlotWidth") || tool.ContainsKey("slotWidth"))
                {
                    string sw = DictStr(tool, "effectiveSlotWidth");
                    if (string.IsNullOrEmpty(sw)) sw = DictStr(tool, "slotWidth");
                    if (!string.IsNullOrEmpty(sw)) sb.Append(" · 锁槽:").Append(sw).Append("mm");
                }
                if (DictBool(tool, "enableReverseCrease"))
                    sb.Append(" · 反压线:开");
                AppendOptionalDielineCtx(sb, tool, "topPanelPos", "盖位", true);
                AppendOptionalDielineCtx(sb, tool, "bottomMainPos", "底大片", true);
                AppendOptionalDielineCtx(sb, tool, "bottomDoubleLock", "双插底", true);
                AppendOptionalDielineCtx(sb, tool, "lockSlit", "锁口", false);
                AppendOptionalDielineCtx(sb, tool, "footW", "插脚宽", false);
                AppendOptionalDielineCtx(sb, tool, "footH", "插脚高", false);
                AppendOptionalDielineCtx(sb, tool, "foldFlap", "折边", false);
                AppendOptionalDielineCtx(sb, tool, "tabH", "凸A", false);
                AppendOptionalDielineCtx(sb, tool, "tabW", "凸B", false);
                AppendOptionalDielineCtx(sb, tool, "sideEar", "侧耳", false);
                AppendOptionalDielineCtx(sb, tool, "lidEar", "盖耳", false);
                AppendOptionalDielineCtx(sb, tool, "bevel", "斜距", false);
                if (DictBool(tool, "isLibraryOpen"))
                    sb.Append(" · 当前打开盒型库");
                string cutLen = DictStr(tool, "cutLengthMm");
                string foldLen = DictStr(tool, "foldLengthMm");
                if (!string.IsNullOrEmpty(cutLen))
                    sb.Append(" · 刀长").Append(cutLen).Append("mm/压痕").Append(foldLen).Append("mm");
                string warnSummary = FormatStringListField(tool, "warnings", 3);
                if (!string.IsNullOrEmpty(warnSummary))
                    sb.Append(" · 工艺提醒：").Append(warnSummary);
                string lastErr = DictStr(tool, "lastError");
                if (!string.IsNullOrEmpty(lastErr))
                    sb.Append(" · 错误：").Append(lastErr);
            }
            else if (pKey == "art")
            {
                sb.Append("文版提取 · 队列 ").Append(DictStr(tool, "itemCount")).Append(" 份")
                    .Append(" · 视图:").Append(DictStr(tool, "viewMode"))
                    .Append(" · 倍率:").Append(DictStr(tool, "scale")).Append("×")
                    .Append(" · 配色:").Append(DictStr(tool, "styleName"))
                    .Append(" · 平滑描边:").Append(DictBool(tool, "smooth") ? "开" : "关");
                string sel = DictStr(tool, "selectedFile");
                if (!string.IsNullOrEmpty(sel))
                    sb.Append(" · 当前文件:").Append(TruncateCtx(sel, 36));
            }
            else if (pKey == "sn")
            {
                sb.Append("流水码 · ").Append(DictStr(tool, "formatName"))
                    .Append(" · 数量 ").Append(DictStr(tool, "count"))
                    .Append(" · 每箱 ").Append(DictStr(tool, "perBox"))
                    .Append(" · ").Append(DictStr(tool, "viewMode")).Append("预览")
                    .Append(" · ").Append(DictStr(tool, "cutName"));
                string first = DictStr(tool, "firstCode");
                string last = DictStr(tool, "lastCode");
                if (!string.IsNullOrEmpty(first))
                    sb.Append(" · 号段 ").Append(first).Append("–").Append(last);
            }
            else if (pKey == "proof")
            {
                sb.Append("包装校验 · 旧版:").Append(string.IsNullOrEmpty(DictStr(tool, "beforeFileName")) ? "未选" : DictStr(tool, "beforeFileName"))
                    .Append(" → 新版:").Append(string.IsNullOrEmpty(DictStr(tool, "afterFileName")) ? "未选" : DictStr(tool, "afterFileName"))
                    .Append(" · ").Append(DictStr(tool, "compareModeName"))
                    .Append(" · 视图:").Append(DictStr(tool, "viewMode"));
                if (DictBool(tool, "hasResult"))
                    sb.Append(" · 当前页差异 ").Append(DictStr(tool, "diffCount")).Append(" 处");
                if (DictBool(tool, "isSettingsDirty"))
                    sb.Append(" · 条件已变更待重校");
            }
            else
            {
                sb.Append(DictStr(tool, "title")).Append(" · ").Append(DictStr(tool, "status"));
            }
        }

        string text = sb.ToString();
        return text.Length > 920 ? (text.Substring(0, 917) + "...") : text;
    }

    static void AppendOptionalDielineCtx(StringBuilder sb, Dictionary<string, object> tool, string key, string label, bool isEnumText)
    {
        if (tool == null || !tool.ContainsKey(key) || tool[key] == null) return;
        string v = DictStr(tool, key);
        if (string.IsNullOrWhiteSpace(v)) return;
        if (isEnumText)
        {
            if (key == "topPanelPos")
                v = (v == "1") ? "上三" : (v == "0" ? "上一" : v);
            else if (key == "bottomMainPos")
                v = (v == "1") ? "下三" : (v == "0" ? "下一" : v);
            else if (key == "bottomDoubleLock")
                v = (v == "1") ? "是" : (v == "2" ? "否" : (v == "0" ? "自动" : v));
            sb.Append(" · ").Append(label).Append(":").Append(v);
            return;
        }
        double num;
        if (double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out num))
        {
            if (num <= 0.0) return;
            sb.Append(" · ").Append(label).Append(":").Append(num.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append("mm");
        }
        else
        {
            sb.Append(" · ").Append(label).Append(":").Append(v);
        }
    }

    public AiUiScreenshot CaptureWorkspaceScreenshot(string target = "active", int maxEdgePx = 1152)
    {
        if (settings != null && !settings.AiAllowWorkspaceVision)
            return AiUiScreenshot.Fail("当前已在设置中关闭「允许 AI 读取当前工具界面状态与截图」。");

        int clampedMax = Math.Max(320, Math.Min(1920, maxEdgePx <= 0 ? 1152 : maxEdgePx));

        return RunOnShellUi(delegate
        {
            try
            {
                if (win == null)
                    return AiUiScreenshot.Fail("主窗口未初始化。");

                bool wantWindow = string.Equals((target ?? "active").Trim(), "window", StringComparison.OrdinalIgnoreCase);
                FrameworkElement visual = null;
                if (!wantWindow && !IsCompactMode)
                {
                    var drawer = Get<FrameworkElement>("WorkspaceDrawerFrame");
                    if (drawer != null && drawer.Visibility == Visibility.Visible && drawer.ActualWidth > 20 && drawer.ActualHeight > 20)
                        visual = drawer;
                }
                if (visual == null)
                {
                    var frame = Get<FrameworkElement>("WindowFrameRoot");
                    if (frame != null && frame.ActualWidth > 20 && frame.ActualHeight > 20)
                        visual = frame;
                }
                if (visual == null)
                    visual = win;

                visual.UpdateLayout();
                double wDip = visual.ActualWidth;
                double hDip = visual.ActualHeight;
                if (wDip <= 2 || hDip <= 2)
                    return AiUiScreenshot.Fail("当前界面尚未完成渲染，无法截图。");

                double dpiX = 96.0;
                double dpiY = 96.0;
                PresentationSource src = PresentationSource.FromVisual(visual);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = 96.0 * src.CompositionTarget.TransformToDevice.M11;
                    dpiY = 96.0 * src.CompositionTarget.TransformToDevice.M22;
                }

                int pxW = Math.Max(1, (int)Math.Round(wDip * dpiX / 96.0));
                int pxH = Math.Max(1, (int)Math.Round(hDip * dpiY / 96.0));

                // Prevent oversized bitmap allocation on high-DPI displays
                double preScale = 1.0;
                if (Math.Max(pxW, pxH) > 2200)
                {
                    preScale = 2200.0 / Math.Max(pxW, pxH);
                    dpiX *= preScale;
                    dpiY *= preScale;
                    pxW = Math.Max(1, (int)Math.Round(wDip * dpiX / 96.0));
                    pxH = Math.Max(1, (int)Math.Round(hDip * dpiY / 96.0));
                }

                // Render via DrawingVisual + VisualBrush to avoid margin/offset clipping
                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    VisualBrush vb = new VisualBrush(visual);
                    vb.Stretch = Stretch.None;
                    vb.AlignmentX = AlignmentX.Left;
                    vb.AlignmentY = AlignmentY.Top;
                    dc.DrawRectangle(vb, null, new Rect(0, 0, wDip, hDip));
                }

                RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();

                BitmapSource finalBmp = rtb;
                int outW = pxW;
                int outH = pxH;
                if (Math.Max(pxW, pxH) > clampedMax)
                {
                    double scale = (double)clampedMax / Math.Max(pxW, pxH);
                    TransformedBitmap scaled = new TransformedBitmap(rtb, new ScaleTransform(scale, scale));
                    scaled.Freeze();
                    finalBmp = scaled;
                    outW = finalBmp.PixelWidth;
                    outH = finalBmp.PixelHeight;
                }

                JpegBitmapEncoder encoder = new JpegBitmapEncoder();
                encoder.QualityLevel = 82;
                encoder.Frames.Add(BitmapFrame.Create(finalBmp));

                byte[] bytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    bytes = ms.ToArray();
                }

                string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Toolbox10AiVision");
                Directory.CreateDirectory(tempDir);
                PruneOldVisionScreenshots(tempDir, 28);

                string filePath = System.IO.Path.Combine(
                    tempDir,
                    "ui_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture) + ".jpg");
                File.WriteAllBytes(filePath, bytes);

                string activeLabel = IsCompactMode ? "AI 伴随窄窗" : ResolvePluginDisplayName(current);
                string sub = (!IsCompactMode && ActiveSession != null && !string.IsNullOrWhiteSpace(ActiveSession.Subtitle))
                    ? (" · " + ActiveSession.Subtitle)
                    : "";

                return new AiUiScreenshot
                {
                    Success = true,
                    FilePath = filePath,
                    Base64Jpeg = Convert.ToBase64String(bytes),
                    MimeType = "image/jpeg",
                    Width = outW,
                    Height = outH,
                    Caption = activeLabel + sub + "（" + (UiTheme.IsDark ? "深色" : "浅色") + " · " + outW + "×" + outH + "）"
                };
            }
            catch (Exception ex)
            {
                return AiUiScreenshot.Fail("界面截图失败：" + ex.Message);
            }
        });
    }

    static void PruneOldVisionScreenshots(string dir, int keepMax)
    {
        try
        {
            string[] files = Directory.GetFiles(dir, "ui_*.jpg");
            if (files.Length <= keepMax) return;
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            int removeCount = files.Length - keepMax;
            for (int i = 0; i < removeCount; i++)
            {
                try { File.Delete(files[i]); } catch { }
            }
        }
        catch { }
    }

    static string DictStr(Dictionary<string, object> d, string key)
    {
        if (d == null || string.IsNullOrEmpty(key)) return "";
        object v;
        if (!d.TryGetValue(key, out v) || v == null) return "";
        return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    static bool DictBool(Dictionary<string, object> d, string key)
    {
        if (d == null || string.IsNullOrEmpty(key)) return false;
        object v;
        if (!d.TryGetValue(key, out v) || v == null) return false;
        bool b;
        return OutputPathGuard.TryConvertBool(v, out b) && b;
    }

    static string FormatStringListField(Dictionary<string, object> d, string key, int maxItems)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
        var list = d[key] as IEnumerable<string>;
        if (list == null) return "";
        List<string> parts = new List<string>();
        foreach (string s in list)
        {
            if (string.IsNullOrWhiteSpace(s)) continue;
            parts.Add(s.Trim());
            if (parts.Count >= maxItems) break;
        }
        return string.Join("；", parts.ToArray());
    }

    static string TruncateCtx(string s, int maxLen)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
        return s.Substring(0, maxLen - 1) + "…";
    }
}
