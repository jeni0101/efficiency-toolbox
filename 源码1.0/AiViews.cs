using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.AI;
using Toolbox.Core;

partial class Studio
{
    private sealed class RejectedAttachmentInfo
    {
        public string Name;
        public string Reason;
    }

    private sealed class ResponsiveMarkdownTableState
    {
        public WeakReference TableCardRef;
        public WeakReference ScrollerRef;
        public WeakReference GridRef;
        public WeakReference ScrollHintRef;
        public double[] MinColWidths;
        public double[] PreferredColWidths;
        public double TotalMinWidth;
        public double TotalPreferredWidth;
        public int ColCount;
        public bool? LastScrollMode;
        public double LastAppliedWidth;
    }

    // Unified single-column AI view controls (ONE root, ONE input, ONE attachment list, ONE message feed)
    Grid homeViewRoot;
    StackPanel emptyTopPanel;
    Button homeExamplesToggleBtn;
    Button homeRecentToggleBtn;
    Button homeHistoryToggleBtn;
    TextBlock homeHistoryLabelText;
    Button emptyWidthToggleBtn;
    Border emptyDrawerHost;
    Border emptyBreathingSpace;

    Grid chatHeaderBar;
    TextBlock composerEngineText;
    Button aiVisionToggleBtn;
    Button aiWidthToggleBtn;
    Button aiHistoryBtn;
    Button aiNewChatBtn;
    Button aiSessionMenuBtn;
    Grid chatFeedContainer;
    ScrollViewer aiChatScroll;
    StackPanel chatMessagesPanel;
    Button scrollToBottomBtn;

    StackPanel aiAttachmentsHost;
    StackPanel aiRejectedHost;
    Border homeAiBoxBorder;
    Grid homeAiComposerWrap;
    AuroraGlowController aiAuroraGlow;
    Action<bool> aiTopShimmerSetActive;
    bool aiAuroraActive;
    bool aiAuditGlowOverride;
    TextBox homeAiInput;
    TextBlock homeAiPlaceholder;
    Button homeAttachBtn;
    Button homeSendBtn;
    Border composerSendIconSlot;

    Border floatingPopoverBackdrop;
    Border floatingPopoverHost;
    Border homeDropOverlay;

    // Unified state (never duplicated across two views)
    readonly List<string> pendingAttachments = new List<string>();
    readonly List<RejectedAttachmentInfo> rejectedAttachments = new List<RejectedAttachmentInfo>();
    readonly List<AiChatEntry> lastRenderedEntries = new List<AiChatEntry>();
    readonly Dictionary<string, FrameworkElement> entryWidgets = new Dictionary<string, FrameworkElement>();
    readonly HashSet<string> expandedThinkingIds = new HashSet<string>(StringComparer.Ordinal);
    readonly HashSet<string> expandedStepDetailIds = new HashSet<string>(StringComparer.Ordinal);
    readonly Dictionary<string, string> resolvedQuickOptionEntries = new Dictionary<string, string>(StringComparer.Ordinal);
    readonly List<ResponsiveMarkdownTableState> responsiveMarkdownTables = new List<ResponsiveMarkdownTableState>();

    bool homeExamplesExpanded;
    bool homeRecentExpanded;
    bool aiHistoryExpanded;
    bool attachmentsExpanded;
    bool isImeComposing;
    bool submitLock;
    bool userScrolledUp;
    bool isPopoverFloating;
    AiOrchestrator wiredOrchestrator;
    CancellationTokenSource aiTurnCts;

    // Persistent AI conversation history & 60ms throttled live streaming renderer
    AiConversationStore aiConversationStore;
    string currentAiConversationId;
    string currentAiConversationTitle;
    string currentAiConversationCreatedUtc;
    string aiHistorySearchQuery = "";
    bool aiWindowClosingHooked;
    bool aiWidthChangedHooked;
    bool aiStartupRestored;
    DispatcherTimer aiStreamRenderTimer;
    AiChatEntry pendingStreamEntry;

    // Pending 1-file proof follow-up state ("帮我对比这两版包装" with 1 file -> keep file 1 until 2nd arrives)
    string pendingProofFirstFile;
    string pendingProofMode = "standard";
    bool? pendingProofAutoAlign;
    bool? pendingProofUseOcr;

    // Last failed draft backup (for safe copy/restore if user typed a new draft after failure)
    string lastFailedDraftText;
    List<string> lastFailedDraftFiles;

    public bool IsHomeExamplesExpanded { get { return homeExamplesExpanded; } }
    public bool IsHomeRecentTasksExpanded { get { return homeRecentExpanded; } }
    public bool IsAiTurnActive
    {
        get { return submitLock || aiTurnCts != null || (aiOrchestrator != null && aiOrchestrator.IsBusy); }
    }

    public string GetAiDraftText()
    {
        return homeAiInput != null ? (homeAiInput.Text ?? "") : "";
    }

    public IList<string> GetPendingAiAttachments()
    {
        return new List<string>(pendingAttachments);
    }

    public bool IsOnlineAiReady()
    {
        if (aiOrchestrator != null)
            return aiOrchestrator.ShouldUseOnline();
        if (settings == null)
            return false;
        if (string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.Model))
            return false;
        if (settings.HasApiKey())
            return true;
        return OpenAiClient.IsLocalEndpoint(settings.BaseUrl);
    }

    public bool SubmitPromptFromPlugin(string prompt, IList<string> attachmentPaths, bool autoSend)
    {
        string trimmed = (prompt ?? "").Trim();
        List<string> files = NormalizeUniquePaths(attachmentPaths);
        if (string.IsNullOrEmpty(trimmed) && files.Count == 0)
            return false;

        if (win != null && !win.Dispatcher.HasShutdownStarted && !win.Dispatcher.CheckAccess())
        {
            win.Dispatcher.BeginInvoke(new Action(delegate
            {
                SubmitPromptFromPluginOnUi(trimmed, files, autoSend);
            }));
            return true;
        }

        return SubmitPromptFromPluginOnUi(trimmed, files, autoSend);
    }

    bool SubmitPromptFromPluginOnUi(string trimmed, List<string> files, bool autoSend)
    {
        if (homeViewRoot == null)
            BuildHomeView();
        WireOrchestratorOnce();

        List<string> validFiles = new List<string>();
        if (files != null)
        {
            for (int i = 0; i < files.Count; i++)
            {
                string reason;
                if (ValidateAttachmentPath(files[i], out reason))
                    validFiles.Add(files[i]);
            }
        }

        CloseAiPopovers(false);
        if (IsCompactMode)
        {
            CloseNarrowHelpOverlay();
            CloseSidebarOverlay();
        }
        else
        {
            if (!aiDockVisibleInWorkspace)
            {
                userToggledAiDockInWorkspace = true;
                aiDockVisibleInWorkspace = true;
                ApplyWorkspaceDrawerColumns();
                UpdateResponsiveChrome();
                RefreshNavVisualStates();
            }
            if (GetEffectiveWindowWidth() < 920.0)
            {
                UiFeedback.ToastInfo("当前窗口较窄，拉宽窗口后可查看右侧主 AI 对话栏", win);
            }
        }

        if (autoSend)
        {
            if (IsAiTurnActive)
            {
                if (validFiles.Count > 0)
                    AttachFilesToAiComposer(validFiles.ToArray());
                if (!string.IsNullOrEmpty(trimmed))
                    FillComposerDraft(trimmed);
                FocusAiInput();
                UiFeedback.ToastInfo("当前 AI 正在回复中，已为你填入输入框，完成后可立即发送", win);
                return false;
            }

            FocusAiInput();
            RunPluginPromptAsync(trimmed, validFiles);
            return true;
        }

        if (validFiles.Count > 0)
            AttachFilesToAiComposer(validFiles.ToArray());
        if (!string.IsNullOrEmpty(trimmed))
            FillComposerDraft(trimmed);
        FocusAiInput();
        return true;
    }

    async void RunPluginPromptAsync(string prompt, List<string> files)
    {
        try
        {
            await SubmitHomeAiPromptAsync(prompt, files);
        }
        catch (Exception ex)
        {
            UiFeedback.ToastError("发送到主 AI 对话失败：" + ex.GetBaseException().Message, win);
        }
    }

    FrameworkElement BuildHomeView()
    {
        if (homeViewRoot != null)
            return homeViewRoot;

        homeViewRoot = new Grid
        {
            Name = "UnifiedAiRoot",
            Background = Brushes.Transparent,
            AllowDrop = true,
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        homeViewRoot.SetResourceReference(TextElement.FontFamilyProperty, "UiFontFamily");
        UiTheme.ApplyTypographyToElement(homeViewRoot);
        RenderOptions.SetClearTypeHint(homeViewRoot, ClearTypeHint.Enabled);
        homeViewRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        homeViewRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        homeViewRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top 2px luminous Antigravity aurora shimmer bar (inset inside rounded AI card top corners, visible only while AI is running!)
        FrameworkElement topShimmerBar = UiMotion.CreateAuroraShimmerBar(out aiTopShimmerSetActive);
        if (topShimmerBar != null)
        {
            topShimmerBar.VerticalAlignment = VerticalAlignment.Top;
            topShimmerBar.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetRow(topShimmerBar, 0);
            Panel.SetZIndex(topShimmerBar, 15);
            homeViewRoot.Children.Add(topShimmerBar);
        }

        // ==================== Row 0: Empty-State Links OR Subtle Chat Session Header ====================
        var topContainer = new Grid();
        Grid.SetRow(topContainer, 0);

        // Empty state: subtle borderless icon+text rows (示例指令 + 加宽按钮, 最近任务, 历史对话)
        emptyTopPanel = new StackPanel
        {
            Name = "AiEmptyTopPanel",
            Margin = new Thickness(14, 12, 10, 0)
        };

        var emptyFirstRow = new Grid();
        emptyFirstRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        emptyFirstRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        homeExamplesToggleBtn = BuildEmptyLinkRow("HomeExamplesToggleBtn", "IconGeoLightbulb", "示例指令", "查看示例指令（点击填入输入框）");
        homeExamplesToggleBtn.Click += delegate { ToggleHomeExamples(null); };
        Grid.SetColumn(homeExamplesToggleBtn, 0);
        emptyFirstRow.Children.Add(homeExamplesToggleBtn);

        emptyWidthToggleBtn = new Button
        {
            Name = "AiEmptyWidthToggleBtn",
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(emptyWidthToggleBtn, "IconButtonCompact");
        emptyWidthToggleBtn.Click += delegate { ToggleAiPanelWide(); };
        Grid.SetColumn(emptyWidthToggleBtn, 1);
        emptyFirstRow.Children.Add(emptyWidthToggleBtn);
        emptyTopPanel.Children.Add(emptyFirstRow);

        homeRecentToggleBtn = BuildEmptyLinkRow("HomeRecentToggleBtn", "IconGeoClock", "最近任务", "查看并恢复最近任务");
        homeRecentToggleBtn.Click += delegate { ToggleHomeRecentTasks(null); };
        emptyTopPanel.Children.Add(homeRecentToggleBtn);

        homeHistoryToggleBtn = BuildEmptyHistoryLinkRow();
        homeHistoryToggleBtn.Click += delegate { ToggleAiHistory(null); };
        emptyTopPanel.Children.Add(homeHistoryToggleBtn);

        emptyDrawerHost = new Border
        {
            Name = "HomeExamplesPanel",
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 6, 6, 6),
            Margin = new Thickness(0, 6, 4, 0),
            Visibility = Visibility.Collapsed
        };
        emptyDrawerHost.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
        emptyDrawerHost.SetResourceReference(Border.BorderBrushProperty, "PanelBorderBrush");
        RenderOptions.SetClearTypeHint(emptyDrawerHost, ClearTypeHint.Enabled);
        emptyTopPanel.Children.Add(emptyDrawerHost);

        topContainer.Children.Add(emptyTopPanel);

        // Active chat state: clean subtle session header (engine status + 界面感知 + 加宽/窄窗 + 历史对话 + 新建对话 + 会话菜单)
        chatHeaderBar = new Grid
        {
            Name = "AiChatHeaderBar",
            Height = 32,
            Margin = new Thickness(14, 8, 10, 4),
            Visibility = Visibility.Collapsed
        };
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chatHeaderBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        composerEngineText = new TextBlock
        {
            Name = "AiEngineStatusText",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = Cursors.Hand,
            ToolTip = "当前 AI 引擎状态（点击打开 AI 设置）"
        };
        composerEngineText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        composerEngineText.MouseLeftButtonDown += delegate { OpenSettings("ai", null); };
        Grid.SetColumn(composerEngineText, 0);
        chatHeaderBar.Children.Add(composerEngineText);

        aiVisionToggleBtn = new Button
        {
            Name = "AiVisionToggleBtn",
            Height = 24,
            Padding = new Thickness(7, 0, 7, 0),
            Margin = new Thickness(4, 0, 2, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = "开启后 AI 可自动感知当前打开的工具界面状态与截图，替你操作软件"
        };
        ApplyStyleIfFound(aiVisionToggleBtn, "GhostButtonCompact");
        AutomationProperties.SetName(aiVisionToggleBtn, "切换 AI 界面感知");
        aiVisionToggleBtn.Click += delegate
        {
            if (settings != null)
            {
                bool next = !settings.AiAllowWorkspaceVision;
                settings.ApplyWorkspaceVisionOption(next, true);
                RefreshVisionToggleVisual();
                UiFeedback.ToastInfo(next ? "已开启 AI 界面感知" : "已关闭 AI 界面感知", win);
            }
        };
        Grid.SetColumn(aiVisionToggleBtn, 1);
        chatHeaderBar.Children.Add(aiVisionToggleBtn);

        aiWidthToggleBtn = new Button
        {
            Name = "AiWidthToggleBtn",
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(1, 0, 1, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(aiWidthToggleBtn, "IconButtonCompact");
        aiWidthToggleBtn.Click += delegate { ToggleAiPanelWide(); };
        Grid.SetColumn(aiWidthToggleBtn, 2);
        chatHeaderBar.Children.Add(aiWidthToggleBtn);

        aiHistoryBtn = new Button
        {
            Name = "AiHistoryBtn",
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(1, 0, 1, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(aiHistoryBtn, "IconButtonCompact");
        UiTheme.ConfigureIconButton(aiHistoryBtn, "IconGeoHistory", 14, "历史对话", null, "IconDefaultBrush");
        AutomationProperties.SetName(aiHistoryBtn, "历史对话");
        aiHistoryBtn.Click += delegate { ToggleAiHistory(null); };
        Grid.SetColumn(aiHistoryBtn, 3);
        chatHeaderBar.Children.Add(aiHistoryBtn);

        aiNewChatBtn = new Button
        {
            Name = "AiNewChatBtn",
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(1, 0, 1, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(aiNewChatBtn, "IconButtonCompact");
        UiTheme.ConfigureIconButton(aiNewChatBtn, "IconGeoPlus", 14, "新建对话（自动保存当前对话）", null, "IconDefaultBrush");
        AutomationProperties.SetName(aiNewChatBtn, "新建对话");
        aiNewChatBtn.Click += delegate { ResetAiChat(); };
        Grid.SetColumn(aiNewChatBtn, 4);
        chatHeaderBar.Children.Add(aiNewChatBtn);

        aiSessionMenuBtn = new Button
        {
            Name = "AiSessionMenuBtn",
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(aiSessionMenuBtn, "IconButtonCompact");
        UiTheme.ConfigureIconButton(aiSessionMenuBtn, "IconGeoMore", 15, "会话菜单", null, "IconDefaultBrush");
        aiSessionMenuBtn.Click += delegate { ShowAiSessionMenu(); };
        Grid.SetColumn(aiSessionMenuBtn, 5);
        chatHeaderBar.Children.Add(aiSessionMenuBtn);

        topContainer.Children.Add(chatHeaderBar);
        homeViewRoot.Children.Add(topContainer);

        // ==================== Row 1: Middle Breathing Space (Empty) OR Chat Feed (Active) ====================
        var middleContainer = new Grid();
        Grid.SetRow(middleContainer, 1);

        // Empty state: generous blank breathing room with NO scrollbar!
        emptyBreathingSpace = new Border
        {
            Background = Brushes.Transparent,
            Visibility = Visibility.Visible
        };
        middleContainer.Children.Add(emptyBreathingSpace);

        // Active chat feed
        chatFeedContainer = new Grid
        {
            Visibility = Visibility.Collapsed
        };

        aiChatScroll = new ScrollViewer
        {
            Name = "AiChatScroll",
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(14, 4, 14, 34)
        };
        RenderOptions.SetClearTypeHint(aiChatScroll, ClearTypeHint.Enabled);
        chatMessagesPanel = new StackPanel
        {
            Name = "AiChatMessagesPanel",
            VerticalAlignment = VerticalAlignment.Top
        };
        RenderOptions.SetClearTypeHint(chatMessagesPanel, ClearTypeHint.Enabled);
        aiChatScroll.Content = chatMessagesPanel;
        aiChatScroll.ScrollChanged += OnAiChatScrollChanged;
        aiChatScroll.SizeChanged += delegate { UpdateResponsiveMarkdownTables(); };
        chatFeedContainer.Children.Add(aiChatScroll);

        // Centered subtle floating back-to-bottom pill (never covers right-aligned 详情/收起 toggles!)
        scrollToBottomBtn = new Button
        {
            Name = "AiScrollToBottomBtn",
            Height = 26,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 6),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            Visibility = Visibility.Collapsed
        };
        ApplyStyleIfFound(scrollToBottomBtn, "TimelineScrollToBottomPill");
        if (scrollToBottomBtn.Style == null)
            ApplyStyleIfFound(scrollToBottomBtn, "SecondaryButtonCompact");
        var scrollPillInner = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        var downIc = UiTheme.BuildStrokeIcon("IconGeoChevronDown", 11, "IconDefaultBrush", 1.5);
        downIc.Margin = new Thickness(0, 0.5, 4, 0);
        scrollPillInner.Children.Add(downIc);
        scrollPillInner.Children.Add(new TextBlock
        {
            Text = "回到底部",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        });
        scrollToBottomBtn.Content = scrollPillInner;
        AutomationProperties.SetName(scrollToBottomBtn, "回到底部");
        scrollToBottomBtn.Click += delegate
        {
            userScrolledUp = false;
            scrollToBottomBtn.Visibility = Visibility.Collapsed;
            if (aiChatScroll != null) aiChatScroll.ScrollToEnd();
        };
        chatFeedContainer.Children.Add(scrollToBottomBtn);

        middleContainer.Children.Add(chatFeedContainer);
        homeViewRoot.Children.Add(middleContainer);

        // ==================== Row 2: Bottom Capsule Composer (Symmetric spacing inside rounded AI card + Antigravity Aurora Glow) ====================
        var composerOuter = new StackPanel
        {
            Margin = new Thickness(14, 4, 14, 12),
            ClipToBounds = false
        };
        Grid.SetRow(composerOuter, 2);

        // Compact attachment rows above composer
        aiAttachmentsHost = new StackPanel
        {
            Name = "AiAttachmentsPanel",
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed
        };
        composerOuter.Children.Add(aiAttachmentsHost);

        // Item-level invalid file reasons strip
        aiRejectedHost = new StackPanel
        {
            Name = "AiRejectedFilesPanel",
            Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed
        };
        composerOuter.Children.Add(aiRejectedHost);

        BuildUnifiedComposerRow(composerOuter);
        homeViewRoot.Children.Add(composerOuter);

        // ==================== Floating Popover Layer (anchored Examples / Recent when space is tight or in chat) ====================
        floatingPopoverBackdrop = new Border
        {
            Background = Brushes.Transparent,
            Visibility = Visibility.Collapsed
        };
        Grid.SetRowSpan(floatingPopoverBackdrop, 3);
        Panel.SetZIndex(floatingPopoverBackdrop, 20);
        floatingPopoverBackdrop.MouseLeftButtonDown += delegate { CloseAiPopovers(true); };
        homeViewRoot.Children.Add(floatingPopoverBackdrop);

        // Clean subtle divider inside floating popover in both Dark & Light themes
        floatingPopoverHost = new Border
        {
            Name = "AiFloatingPopover",
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 8, 8, 8),
            Margin = new Thickness(14, 44, 14, 68),
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed
        };
        floatingPopoverHost.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
        floatingPopoverHost.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
        RenderOptions.SetClearTypeHint(floatingPopoverHost, ClearTypeHint.Enabled);
        Grid.SetRowSpan(floatingPopoverHost, 3);
        Panel.SetZIndex(floatingPopoverHost, 21);
        homeViewRoot.Children.Add(floatingPopoverHost);

        // ==================== Subtle Neutral Drag-and-Drop Overlay ====================
        homeDropOverlay = new Border
        {
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1.5)
        };
        homeDropOverlay.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
        homeDropOverlay.SetResourceReference(Border.BorderBrushProperty, "FocusRingBrush");
        RenderOptions.SetClearTypeHint(homeDropOverlay, ClearTypeHint.Enabled);
        homeDropOverlay.Opacity = 0.94;
        var dropStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var dropIcon = UiTheme.BuildStrokeIcon("IconGeoAttach", 22, "IconPrimaryBrush");
        dropIcon.Margin = new Thickness(0, 0, 0, 8);
        dropStack.Children.Add(dropIcon);
        var dropT1 = new TextBlock { Text = "松开添加文件", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center };
        dropT1.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        dropStack.Children.Add(dropT1);
        var dropT2 = new TextBlock { Text = "支持 PDF / AI / 图片（PNG/JPG）或文件夹", FontSize = 12, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        dropT2.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        dropStack.Children.Add(dropT2);
        homeDropOverlay.Child = dropStack;
        Grid.SetRowSpan(homeDropOverlay, 3);
        Panel.SetZIndex(homeDropOverlay, 30);
        homeViewRoot.Children.Add(homeDropOverlay);

        // Drag-drop handled exclusively by hit AI pane (no double import)
        homeViewRoot.PreviewDragOver += delegate(object s, DragEventArgs e)
        {
            if (!homeViewRoot.IsVisible) return;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
                homeDropOverlay.Visibility = Visibility.Visible;
            }
        };
        homeViewRoot.DragLeave += delegate { homeDropOverlay.Visibility = Visibility.Collapsed; };
        homeViewRoot.PreviewDrop += delegate(object s, DragEventArgs e)
        {
            homeDropOverlay.Visibility = Visibility.Collapsed;
            if (!homeViewRoot.IsVisible) return;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0)
            {
                e.Handled = true;
                AttachFilesToAiComposer(files);
            }
        };

        homeViewRoot.SizeChanged += delegate
        {
            UpdateChatBubbleMaxWidths();
            UpdateResponsiveMarkdownTables();
            if (homeExamplesExpanded || homeRecentExpanded || aiHistoryExpanded)
                RefreshActiveDrawerPresentation();
        };

        WireOrchestratorOnce();
        HookAiLifecycleOnce();
        TryRestoreLastSavedConversationOnce();
        RefreshAiWidthToggleVisuals();
        RefreshHistoryBadgeCount();
        RefreshAiStageMode();
        RefreshComposerEngineBadge();
        RefreshVisionToggleVisual();
        UpdateSendButtonState();
        return homeViewRoot;
    }

    Button BuildEmptyHistoryLinkRow()
    {
        var btn = new Button
        {
            Name = "HomeHistoryToggleBtn",
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(4, 0, 8, 0),
            Margin = new Thickness(-4, 0, 0, 2),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = "查看、搜索并恢复历史 AI 对话"
        };
        ApplyStyleIfFound(btn, "CompactLinkRowButton");
        if (btn.Style == null)
        {
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = UiTheme.BuildStrokeIcon("IconGeoHistory", 16, "IconDefaultBrush");
        icon.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(icon);

        homeHistoryLabelText = new TextBlock
        {
            Text = "历史对话",
            FontSize = 13.5,
            FontWeight = FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        homeHistoryLabelText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        row.Children.Add(homeHistoryLabelText);

        btn.Content = row;
        AutomationProperties.SetName(btn, "历史对话");
        return btn;
    }

    AiConversationStore GetAiConversationStore()
    {
        if (aiConversationStore == null)
            aiConversationStore = AiConversationStore.Default;
        return aiConversationStore;
    }

    void HookAiLifecycleOnce()
    {
        if (!aiWidthChangedHooked)
        {
            aiWidthChangedHooked = true;
            AiPanelWideChanged += delegate(bool isWide)
            {
                if (win != null && !win.Dispatcher.CheckAccess())
                    win.Dispatcher.BeginInvoke(new Action(RefreshAiWidthToggleVisuals));
                else
                    RefreshAiWidthToggleVisuals();
            };
        }
        if (!aiWindowClosingHooked && win != null)
        {
            aiWindowClosingHooked = true;
            win.Closing += delegate
            {
                try { SaveCurrentAiConversation(true); }
                catch { }
            };
        }
        if (aiStreamRenderTimer == null)
        {
            aiStreamRenderTimer = new DispatcherTimer(DispatcherPriority.Render);
            aiStreamRenderTimer.Interval = TimeSpan.FromMilliseconds(60);
            aiStreamRenderTimer.Tick += delegate
            {
                FlushPendingStreamRender();
            };
        }
    }

    void FlushPendingStreamRender()
    {
        if (aiStreamRenderTimer != null)
            aiStreamRenderTimer.Stop();
        AiChatEntry entry = pendingStreamEntry;
        pendingStreamEntry = null;
        if (entry != null)
            UpsertChatEntry(entry);
    }

    void TryRestoreLastSavedConversationOnce()
    {
        if (aiStartupRestored || aiOrchestrator == null)
            return;
        aiStartupRestored = true;
        try
        {
            if (lastRenderedEntries.Count > 0 || aiOrchestrator.Entries.Count > 0)
                return;
            AiConversationStore store = GetAiConversationStore();
            if (store == null) return;
            if (string.IsNullOrWhiteSpace(store.LastActiveConversationId))
                return;
            AiSavedConversation saved = store.GetConversation(store.LastActiveConversationId);
            if (saved == null || saved.Turns == null || saved.Turns.Count == 0)
                return;
            currentAiConversationId = saved.Id;
            currentAiConversationTitle = saved.Title;
            currentAiConversationCreatedUtc = saved.CreatedUtc;
            aiOrchestrator.RestoreConversationSnapshot(saved);
        }
        catch { }
    }

    void SaveCurrentAiConversation(bool markAsLastActive)
    {
        if (aiOrchestrator == null)
            return;
        try
        {
            if (string.IsNullOrWhiteSpace(currentAiConversationId))
                currentAiConversationId = Guid.NewGuid().ToString("N");

            AiSavedConversation snap = aiOrchestrator.ExportConversationSnapshot(
                currentAiConversationId,
                currentAiConversationTitle,
                currentAiConversationCreatedUtc);

            if (snap == null || snap.Turns == null || snap.Turns.Count == 0)
                return;

            currentAiConversationTitle = snap.Title;
            currentAiConversationCreatedUtc = snap.CreatedUtc;
            GetAiConversationStore().SaveConversation(snap, markAsLastActive);
            RefreshHistoryBadgeCount();
        }
        catch { }
    }

    void RefreshHistoryBadgeCount()
    {
        try
        {
            int count = GetAiConversationStore().ListConversations(null).Count;
            if (homeHistoryLabelText != null)
                homeHistoryLabelText.Text = count > 0 ? ("历史对话（" + count + "）") : "历史对话";
            if (aiHistoryBtn != null)
                aiHistoryBtn.ToolTip = count > 0 ? ("历史对话（已保存 " + count + " 条）") : "历史对话";
        }
        catch { }
    }

    void RefreshAiWidthToggleVisuals()
    {
        bool wide = false;
        try { wide = IsAiPanelWide(); } catch { }
        string iconKey = wide ? "IconGeoCollapseWidth" : "IconGeoExpandWidth";
        string tip = wide ? "恢复标准对话宽度" : "展开更宽对话区";

        if (aiWidthToggleBtn != null)
        {
            UiTheme.ConfigureIconButton(aiWidthToggleBtn, iconKey, 14, tip, null, "IconDefaultBrush");
            AutomationProperties.SetName(aiWidthToggleBtn, tip);
        }
        if (emptyWidthToggleBtn != null)
        {
            UiTheme.ConfigureIconButton(emptyWidthToggleBtn, iconKey, 14, tip, null, "IconDefaultBrush");
            AutomationProperties.SetName(emptyWidthToggleBtn, tip);
        }
    }

    Button BuildEmptyLinkRow(string name, string iconGeoKey, string text, string tooltip)
    {
        var btn = new Button
        {
            Name = name,
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(4, 0, 8, 0),
            Margin = new Thickness(-4, 0, 0, 2),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = tooltip
        };
        ApplyStyleIfFound(btn, "CompactLinkRowButton");
        if (btn.Style == null)
        {
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = UiTheme.BuildStrokeIcon(iconGeoKey, 16, "IconDefaultBrush");
        icon.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(icon);

        var lbl = new TextBlock
        {
            Text = text,
            FontSize = 13.5,
            FontWeight = FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        row.Children.Add(lbl);

        btn.Content = row;
        AutomationProperties.SetName(btn, text);
        return btn;
    }

    void BuildUnifiedComposerRow(StackPanel parent)
    {
        // Paperclip W=28 + 6 DIP gap + Capsule W=* (H=38, R=19, pad 14/5, white circle D=28, solid arrow D=13)
        var row = new Grid { ClipToBounds = false };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        homeAttachBtn = new Button
        {
            Name = "HomeAttachBtn",
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 5),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(homeAttachBtn, "IconButtonCompact");
        UiTheme.ConfigureIconButton(homeAttachBtn, "IconGeoPaperclip", 18, "添加附件", null, "IconDefaultBrush");
        homeAttachBtn.Click += delegate { PickAttachmentsForComposer(); };
        Grid.SetColumn(homeAttachBtn, 0);
        row.Children.Add(homeAttachBtn);

        homeAiComposerWrap = new Grid
        {
            Name = "HomeAiComposerWrap",
            ClipToBounds = false
        };

        homeAiBoxBorder = new Border
        {
            Name = "HomeAiBoxBorder",
            MinHeight = 38,
            CornerRadius = new CornerRadius(19),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 3, 4, 3),
            SnapsToDevicePixels = true
        };
        homeAiBoxBorder.SetResourceReference(Border.BackgroundProperty, "ComposerBg");
        homeAiBoxBorder.SetResourceReference(Border.BorderBrushProperty, "ComposerBorderBrush");
        RenderOptions.SetClearTypeHint(homeAiBoxBorder, ClearTypeHint.Enabled);
        homeAiBoxBorder.IsKeyboardFocusWithinChanged += delegate
        {
            if (homeAiBoxBorder == null) return;
            homeAiBoxBorder.SetResourceReference(
                Border.BorderBrushProperty,
                homeAiBoxBorder.IsKeyboardFocusWithin ? "BorderBrushStrong" : "ComposerBorderBrush");
        };

        var capsuleGrid = new Grid();
        capsuleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        capsuleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var textWrap = new Grid { VerticalAlignment = VerticalAlignment.Center };

        homeAiInput = new TextBox
        {
            Name = "HomeAiInput",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 13.5,
            FontWeight = FontWeights.Normal,
            MinHeight = 28,
            MaxHeight = 84, // ~4 visible lines before internal scrolling
            Padding = new Thickness(0, 2, 4, 2),
            VerticalContentAlignment = VerticalAlignment.Center,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(homeAiInput, "ComposerTextBox");
        homeAiInput.Background = Brushes.Transparent;
        homeAiInput.BorderThickness = new Thickness(0);
        homeAiInput.IsReadOnly = false;
        homeAiInput.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
        homeAiInput.SetResourceReference(TextBox.CaretBrushProperty, "TextPrimaryBrush");
        homeAiInput.SetResourceReference(TextBox.SelectionBrushProperty, "SelectedBg");
        AutomationProperties.SetName(homeAiInput, "一句话完成任务");

        homeAiPlaceholder = new TextBlock
        {
            Name = "HomeAiPlaceholder",
            Text = "一句话完成任务",
            FontSize = 13.5,
            FontWeight = FontWeights.Normal,
            Margin = new Thickness(5, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        homeAiPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "PlaceholderBrush");

        // Chinese IME composition tracking so Enter committing a Chinese candidate NEVER submits!
        TextCompositionManager.AddPreviewTextInputStartHandler(homeAiInput, delegate
        {
            isImeComposing = true;
            UpdatePlaceholderVisibility();
        });
        TextCompositionManager.AddPreviewTextInputUpdateHandler(homeAiInput, delegate(object s, TextCompositionEventArgs e)
        {
            isImeComposing = e.TextComposition != null && !string.IsNullOrEmpty(e.TextComposition.CompositionText);
            UpdatePlaceholderVisibility();
        });
        TextCompositionManager.AddPreviewTextInputHandler(homeAiInput, delegate
        {
            isImeComposing = false;
            UpdatePlaceholderVisibility();
        });

        homeAiInput.TextChanged += delegate
        {
            UpdatePlaceholderVisibility();
            UpdateComposerMultilineGeometry();
            UpdateSendButtonState();
        };
        homeAiInput.LostKeyboardFocus += delegate
        {
            isImeComposing = false;
            UpdatePlaceholderVisibility();
        };
        homeAiInput.PreviewKeyDown += async delegate(object s, KeyEventArgs e)
        {
            // Never intercept IME candidate confirmation keys!
            if (e.Key == Key.ImeProcessed)
                return;

            if (e.Key == Key.Enter)
            {
                if (isImeComposing)
                    return;

                // Shift+Enter inserts a newline cleanly (AcceptsReturn=true handles insertion)
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    return;

                if (Keyboard.Modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    await SubmitFromUnifiedComposerAsync();
                }
            }
        };

        textWrap.Children.Add(homeAiInput);
        textWrap.Children.Add(homeAiPlaceholder);
        Grid.SetColumn(textWrap, 0);
        capsuleGrid.Children.Add(textWrap);

        // High-contrast circular send/stop button (D=28, crisp solid paper-plane D=14.5 optically centered)
        homeSendBtn = new Button
        {
            Name = "HomeAiSendBtn",
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Margin = new Thickness(4, 1, 0, 1),
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(homeSendBtn, "SendCircleButton");
        composerSendIconSlot = new Border
        {
            Width = 16,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        homeSendBtn.Content = composerSendIconSlot;
        AutomationProperties.SetName(homeSendBtn, "发送指令");
        homeSendBtn.Click += async delegate
        {
            if (IsAiTurnActive)
            {
                CancelActiveAiTurn();
            }
            else
            {
                await SubmitFromUnifiedComposerAsync();
            }
        };
        Grid.SetColumn(homeSendBtn, 1);
        capsuleGrid.Children.Add(homeSendBtn);

        homeAiBoxBorder.Child = capsuleGrid;
        homeAiComposerWrap.Children.Add(homeAiBoxBorder);
        aiAuroraGlow = UiMotion.AttachAuroraGlow(homeAiBoxBorder, homeAiComposerWrap, 19.0, 1.5, 10.0);

        Grid.SetColumn(homeAiComposerWrap, 2);
        row.Children.Add(homeAiComposerWrap);

        parent.Children.Add(row);
    }

    void WireOrchestratorOnce()
    {
        if (aiOrchestrator == null || wiredOrchestrator == aiOrchestrator)
            return;

        wiredOrchestrator = aiOrchestrator;

        // Bind immutable TaskId verification callbacks to Studio host!
        aiOrchestrator.ResolveActiveTaskId = delegate(string pluginKey)
        {
            if (pluginManager == null || string.IsNullOrWhiteSpace(pluginKey)) return null;
            IToolTaskSession active = ActiveSession;
            if (active != null && string.Equals(active.PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase) && IsTaskOpen(active.TaskId))
                return active.TaskId;
            IToolTaskSession recent = pluginManager.GetMostRecentSession(pluginKey);
            if (recent != null && IsTaskOpen(recent.TaskId))
                return recent.TaskId;
            return null;
        };
        aiOrchestrator.IsTaskOpen = delegate(string taskId)
        {
            return IsTaskOpen(taskId);
        };
        aiOrchestrator.ResolveTaskSession = delegate(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId) || pluginManager == null || !IsTaskOpen(taskId))
                return null;
            return pluginManager.GetSession(taskId);
        };
        aiOrchestrator.CaptureLiveWorkspaceContext = delegate
        {
            try
            {
                if (settings != null && !settings.AiAllowWorkspaceVision)
                    return "";
                return FormatLiveWorkspaceContextForPrompt();
            }
            catch
            {
                return "";
            }
        };

        aiOrchestrator.Updated += delegate(AiTurnUpdate update)
        {
            if (win == null || win.Dispatcher.HasShutdownStarted) return;
            if (win.Dispatcher.CheckAccess())
                OnAiOrchestratorUpdated(update);
            else
                win.Dispatcher.BeginInvoke(new Action(delegate { OnAiOrchestratorUpdated(update); }));
        };
    }

    // ==================== Shell <-> AI Contract Methods (#8) ====================

    void FocusAiInput()
    {
        if (homeAiInput == null) return;
        try
        {
            if (!homeAiInput.IsKeyboardFocusWithin)
            {
                homeAiInput.Focus();
                Keyboard.Focus(homeAiInput);
            }
        }
        catch { }
    }

    bool HandleAiEscapeKey()
    {
        if (homeExamplesExpanded || homeRecentExpanded || aiHistoryExpanded || isPopoverFloating)
        {
            CloseAiPopovers(true);
            return true;
        }
        return false;
    }

    void CancelActiveAiTurn()
    {
        CancellationTokenSource cts = aiTurnCts;
        if (cts != null)
        {
            try { cts.Cancel(); }
            catch { }
        }
    }

    void RefreshAiThemeVisuals()
    {
        RefreshComposerEngineBadge();
        RefreshVisionToggleVisual();
        RefreshAiWidthToggleVisuals();
        RefreshHistoryBadgeCount();
        UpdateSendButtonState();
        if (homeExamplesExpanded || homeRecentExpanded || aiHistoryExpanded)
            RefreshActiveDrawerPresentation();
        RebuildAllRenderedEntries();
    }

    void RefreshVisionToggleVisual()
    {
        if (aiVisionToggleBtn == null) return;
        bool on = settings == null || settings.AiAllowWorkspaceVision;
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var ic = UiTheme.BuildStrokeIcon("IconGeoEye", 12, on ? "SuccessBrush" : "IconMutedBrush");
        ic.Margin = new Thickness(0, 0, 4, 0);
        sp.Children.Add(ic);
        var lbl = new TextBlock
        {
            Text = on ? "界面感知" : "感知关",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextSecondaryBrush" : "TextMutedBrush");
        sp.Children.Add(lbl);
        aiVisionToggleBtn.Content = sp;
        aiVisionToggleBtn.ToolTip = on
            ? "界面感知已开启：AI 可读取当前工具状态与截图（点击关闭）"
            : "界面感知已关闭：AI 不会读取当前工具界面（点击开启）";
    }

    void RefreshComposerEngineBadge()
    {
        if (composerEngineText == null || settings == null) return;
        bool online = aiOrchestrator != null && aiOrchestrator.ShouldUseOnline();
        if (online)
        {
            string label = string.IsNullOrWhiteSpace(settings.Model) ? settings.ProviderPreset : settings.Model;
            if (label != null && label.Length > 18) label = label.Substring(0, 16) + "…";
            composerEngineText.Text = "在线 · " + label;
        }
        else
        {
            composerEngineText.Text = "离线引擎";
        }
    }

    public void RebuildHomeRecentTasks()
    {
        if (homeRecentExpanded)
            RefreshActiveDrawerPresentation();
    }

    public void ToggleHomeExamples(bool? expanded)
    {
        bool next = expanded.HasValue ? expanded.Value : !homeExamplesExpanded;
        homeExamplesExpanded = next;
        if (next)
        {
            homeRecentExpanded = false;
            aiHistoryExpanded = false;
        }
        RefreshActiveDrawerPresentation();
    }

    public void ToggleHomeRecentTasks(bool? expanded)
    {
        bool next = expanded.HasValue ? expanded.Value : !homeRecentExpanded;
        homeRecentExpanded = next;
        if (next)
        {
            homeExamplesExpanded = false;
            aiHistoryExpanded = false;
        }
        RefreshActiveDrawerPresentation();
    }

    public void ToggleAiHistory(bool? expanded)
    {
        bool next = expanded.HasValue ? expanded.Value : !aiHistoryExpanded;
        aiHistoryExpanded = next;
        if (next)
        {
            homeExamplesExpanded = false;
            homeRecentExpanded = false;
            aiHistorySearchQuery = "";
            SaveCurrentAiConversation(true);
        }
        RefreshActiveDrawerPresentation();
    }

    void CloseAiPopovers(bool focusInput)
    {
        homeExamplesExpanded = false;
        homeRecentExpanded = false;
        aiHistoryExpanded = false;
        isPopoverFloating = false;
        if (emptyDrawerHost != null)
        {
            emptyDrawerHost.Visibility = Visibility.Collapsed;
            emptyDrawerHost.Child = null;
        }
        if (floatingPopoverHost != null)
        {
            floatingPopoverHost.Visibility = Visibility.Collapsed;
            floatingPopoverHost.Child = null;
        }
        if (floatingPopoverBackdrop != null)
        {
            floatingPopoverBackdrop.Visibility = Visibility.Collapsed;
        }
        UpdateLinkRowHighlight();
        if (focusInput) FocusAiInput();
    }

    void UpdateLinkRowHighlight()
    {
        if (homeExamplesToggleBtn != null)
            homeExamplesToggleBtn.Tag = homeExamplesExpanded ? "Active" : null;
        if (homeRecentToggleBtn != null)
            homeRecentToggleBtn.Tag = homeRecentExpanded ? "Active" : null;
        if (homeHistoryToggleBtn != null)
            homeHistoryToggleBtn.Tag = aiHistoryExpanded ? "Active" : null;
    }

    void RefreshActiveDrawerPresentation()
    {
        UpdateLinkRowHighlight();

        if (!homeExamplesExpanded && !homeRecentExpanded && !aiHistoryExpanded)
        {
            CloseAiPopovers(false);
            return;
        }

        FrameworkElement content = homeExamplesExpanded
            ? BuildHomeExamplesContent()
            : (aiHistoryExpanded ? BuildAiHistoryDrawerContent() : BuildRecentTasksDrawerContent());

        bool hasChat = lastRenderedEntries.Count > 0;
        double rootHeight = homeViewRoot != null ? homeViewRoot.ActualHeight : 0;
        bool useFloating = hasChat || (rootHeight > 0 && rootHeight < 340);

        if (useFloating)
        {
            isPopoverFloating = true;
            if (emptyDrawerHost != null)
            {
                emptyDrawerHost.Visibility = Visibility.Collapsed;
                emptyDrawerHost.Child = null;
            }
            if (floatingPopoverHost != null)
            {
                floatingPopoverHost.Child = content;
                floatingPopoverHost.MaxHeight = rootHeight > 160 ? Math.Max(140, rootHeight - 130) : 260;
                floatingPopoverHost.Visibility = Visibility.Visible;
                UiMotion.SlideFadeIn(floatingPopoverHost, 0, -6, UiMotion.MenuDropdownMs);
            }
            if (floatingPopoverBackdrop != null)
                floatingPopoverBackdrop.Visibility = Visibility.Visible;
        }
        else
        {
            isPopoverFloating = false;
            if (floatingPopoverHost != null)
            {
                floatingPopoverHost.Visibility = Visibility.Collapsed;
                floatingPopoverHost.Child = null;
            }
            if (floatingPopoverBackdrop != null)
                floatingPopoverBackdrop.Visibility = Visibility.Collapsed;

            if (emptyDrawerHost != null)
            {
                emptyDrawerHost.Child = content;
                emptyDrawerHost.MaxHeight = rootHeight > 220 ? Math.Max(140, rootHeight - 190) : 260;
                emptyDrawerHost.Visibility = Visibility.Visible;
                UiMotion.SlideFadeIn(emptyDrawerHost, 0, -4, UiMotion.MenuDropdownMs);
            }
        }
    }

    FrameworkElement BuildHomeExamplesContent()
    {
        var list = new StackPanel();
        string[] examples = new string[]
        {
            "帮我生成一个长300宽200高60的厂用双壁飞机盒",
            "看看我现在的界面，检查当前刀线有没有问题",
            "生成 100 个流水码",
            "帮我对比这两版包装"
        };

        for (int i = 0; i < examples.Length; i++)
        {
            string prompt = examples[i];
            var btn = new Button
            {
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, i == 0 ? 0 : 2, 0, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                ToolTip = "点击填入输入框"
            };
            ApplyStyleIfFound(btn, "CompactLinkRowButton");
            if (btn.Style == null)
            {
                btn.Background = Brushes.Transparent;
                btn.BorderThickness = new Thickness(0);
            }

            var txt = new TextBlock
            {
                Text = prompt,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            txt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            btn.Content = txt;
            AutomationProperties.SetName(btn, "示例：" + prompt);

            // Section 03: examples ONLY fill the input box, NEVER auto-submit!
            btn.Click += delegate
            {
                FillComposerDraft(prompt);
                CloseAiPopovers(true);
            };
            list.Children.Add(btn);
        }

        return list;
    }

    void FillComposerDraft(string text)
    {
        if (homeAiInput == null) return;
        homeAiInput.Text = text ?? "";
        homeAiInput.CaretIndex = homeAiInput.Text.Length;
        UpdatePlaceholderVisibility();
        UpdateComposerMultilineGeometry();
        UpdateSendButtonState();
    }

    FrameworkElement BuildRecentTasksDrawerContent()
    {
        var records = settings != null && settings.RecentTasks != null
            ? settings.RecentTasks
            : new List<RecentTaskRecord>();

        if (records.Count == 0)
        {
            var emptyTxt = new TextBlock
            {
                Text = "还没有最近任务",
                FontSize = 12.5,
                Margin = new Thickness(10, 10, 10, 10)
            };
            emptyTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            return emptyTxt;
        }

        var stack = new StackPanel();
        for (int i = 0; i < records.Count; i++)
        {
            var rec = records[i];
            if (rec == null) continue;
            stack.Children.Add(BuildRecentTaskRow(rec));
        }

        // Section 03: show up to 5 rows by default, scroll if more
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = records.Count > 5 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 5 * 40 + 4,
            Content = stack
        };
        RenderOptions.SetClearTypeHint(scroll, ClearTypeHint.Enabled);
        return scroll;
    }

    FrameworkElement BuildRecentTaskRow(RecentTaskRecord rec)
    {
        string displayTitle = !string.IsNullOrWhiteSpace(rec.Title)
            ? rec.Title
            : (!string.IsNullOrWhiteSpace(rec.PluginName) ? rec.PluginName : ResolvePluginDisplayName(rec.PluginKey));
        string tip = string.IsNullOrWhiteSpace(rec.Subtitle)
            ? displayTitle
            : (displayTitle + " · " + rec.Subtitle);

        var rowBtn = new Button
        {
            Height = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 0, 8, 0),
            Margin = new Thickness(0, 1, 0, 1),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = tip
        };
        ApplyStyleIfFound(rowBtn, "CompactLinkRowButton");
        if (rowBtn.Style == null)
        {
            rowBtn.Background = Brushes.Transparent;
            rowBtn.BorderThickness = new Thickness(0);
        }
        AutomationProperties.SetName(rowBtn, "最近任务 " + displayTitle);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string iconKey = !string.IsNullOrEmpty(rec.IconGeoKey) ? rec.IconGeoKey : ResolvePluginIconGeoKey(rec.PluginKey);
        var icon = UiTheme.BuildStrokeIcon(iconKey, 15, "IconDefaultBrush");
        icon.Margin = new Thickness(0, 0, 9, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var titleTxt = new TextBlock
        {
            Text = displayTitle,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(titleTxt, 1);
        grid.Children.Add(titleTxt);

        var timeTxt = new TextBlock
        {
            Text = rec.FormatDisplayTime(),
            FontSize = 11.5,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        timeTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        Grid.SetColumn(timeTxt, 2);
        grid.Children.Add(timeTxt);

        rowBtn.Content = grid;
        RecentTaskRecord captured = rec;
        rowBtn.Click += delegate
        {
            CloseAiPopovers(false);
            RestoreRecentTask(captured);
        };
        return rowBtn;
    }

    FrameworkElement BuildAiHistoryDrawerContent()
    {
        var root = new StackPanel();

        // Top row: Title + New Chat shortcut
        var header = new Grid { Margin = new Thickness(4, 2, 4, 6) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var allConvs = GetAiConversationStore().ListConversations(null);
        var hdrTitle = new TextBlock
        {
            Text = "历史对话（" + allConvs.Count + "）",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        hdrTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(hdrTitle, 0);
        header.Children.Add(hdrTitle);

        var newBtn = new Button
        {
            Content = "+ 新建对话",
            Height = 22,
            Padding = new Thickness(7, 0, 7, 0),
            FontSize = 11.5,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(newBtn, "GhostButtonCompact");
        newBtn.Click += delegate
        {
            CloseAiPopovers(false);
            ResetAiChat();
        };
        Grid.SetColumn(newBtn, 1);
        header.Children.Add(newBtn);
        root.Children.Add(header);

        // Search input box
        var searchBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(2, 0, 2, 6)
        };
        searchBorder.SetResourceReference(Border.BackgroundProperty, "InputBg");
        searchBorder.SetResourceReference(Border.BorderBrushProperty, "PanelBorderBrush");

        var searchWrap = new Grid();
        var searchBox = new TextBox
        {
            Name = "AiHistorySearchBox",
            Text = aiHistorySearchQuery ?? "",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 12,
            Padding = new Thickness(0, 1, 0, 1),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        searchBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
        searchBox.SetResourceReference(TextBox.CaretBrushProperty, "TextPrimaryBrush");

        var searchPlaceholder = new TextBlock
        {
            Text = "搜索历史对话标题或内容…",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(aiHistorySearchQuery) ? Visibility.Visible : Visibility.Collapsed
        };
        searchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "PlaceholderBrush");

        searchWrap.Children.Add(searchBox);
        searchWrap.Children.Add(searchPlaceholder);
        searchBorder.Child = searchWrap;
        root.Children.Add(searchBorder);

        var listHost = new StackPanel();
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = 260,
            Content = listHost
        };
        RenderOptions.SetClearTypeHint(scroll, ClearTypeHint.Enabled);
        root.Children.Add(scroll);

        Action populateList = null;
        populateList = delegate
        {
            listHost.Children.Clear();
            List<AiSavedConversation> items = GetAiConversationStore().ListConversations(aiHistorySearchQuery);
            if (items.Count == 0)
            {
                var empty = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(aiHistorySearchQuery) ? "还没有保存的历史对话" : "没有找到匹配的历史对话",
                    FontSize = 12,
                    Margin = new Thickness(8, 12, 8, 12),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                listHost.Children.Add(empty);
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                AiSavedConversation conv = items[i];
                bool isCurrent = !string.IsNullOrWhiteSpace(currentAiConversationId)
                    && string.Equals(conv.Id, currentAiConversationId, StringComparison.OrdinalIgnoreCase);

                var rowCard = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 6, 4, 6),
                    Margin = new Thickness(0, 1, 0, 2),
                    Cursor = Cursors.Hand
                };
                if (isCurrent)
                    rowCard.SetResourceReference(Border.BackgroundProperty, "SelectedBg");
                else
                    rowCard.Background = Brushes.Transparent;

                rowCard.MouseEnter += delegate
                {
                    if (!isCurrent) rowCard.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                };
                rowCard.MouseLeave += delegate
                {
                    if (!isCurrent) rowCard.Background = Brushes.Transparent;
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var titleTxt = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(conv.Title) ? "未命名对话" : conv.Title,
                    FontSize = 12.5,
                    FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                textStack.Children.Add(titleTxt);

                var metaTxt = new TextBlock
                {
                    Text = conv.MessageCount + " 条消息 · " + conv.FormatRelativeTime() + (isCurrent ? " · 当前" : ""),
                    FontSize = 11,
                    Margin = new Thickness(0, 1.5, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                metaTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                textStack.Children.Add(metaTxt);

                Grid.SetColumn(textStack, 0);
                g.Children.Add(textStack);

                string capturedId = conv.Id;
                var delBtn = new Button
                {
                    Width = 22,
                    Height = 22,
                    Padding = new Thickness(0),
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    Content = UiTheme.BuildStrokeIcon("IconGeoClose", 10, "IconMutedBrush"),
                    ToolTip = "删除这条历史对话"
                };
                delBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    e.Handled = true;
                    GetAiConversationStore().DeleteConversation(capturedId);
                    if (string.Equals(currentAiConversationId, capturedId, StringComparison.OrdinalIgnoreCase))
                    {
                        currentAiConversationId = Guid.NewGuid().ToString("N");
                        currentAiConversationTitle = "";
                        currentAiConversationCreatedUtc = "";
                        if (aiOrchestrator != null) aiOrchestrator.ResetConversation();
                    }
                    RefreshHistoryBadgeCount();
                    hdrTitle.Text = "历史对话（" + GetAiConversationStore().ListConversations(null).Count + "）";
                    populateList();
                };
                Grid.SetColumn(delBtn, 1);
                g.Children.Add(delBtn);

                rowCard.Child = g;
                rowCard.MouseLeftButtonUp += delegate
                {
                    SwitchToSavedConversation(capturedId);
                };
                listHost.Children.Add(rowCard);
            }
        };

        searchBox.TextChanged += delegate
        {
            aiHistorySearchQuery = searchBox.Text ?? "";
            searchPlaceholder.Visibility = string.IsNullOrEmpty(aiHistorySearchQuery) ? Visibility.Visible : Visibility.Collapsed;
            populateList();
        };

        populateList();
        return root;
    }

    void SwitchToSavedConversation(string conversationId)
    {
        if (string.IsNullOrWhiteSpace(conversationId) || aiOrchestrator == null)
            return;
        if (IsAiTurnActive)
        {
            UiFeedback.ToastWarning("请等待当前 AI 回复完成或先停止任务后再切换历史对话", win);
            return;
        }

        // Save current chat first so nothing is ever lost
        if (!string.Equals(currentAiConversationId, conversationId, StringComparison.OrdinalIgnoreCase))
            SaveCurrentAiConversation(false);

        AiSavedConversation saved = GetAiConversationStore().GetConversation(conversationId);
        if (saved == null)
            return;

        ClearPendingProofFollowUp();
        currentAiConversationId = saved.Id;
        currentAiConversationTitle = saved.Title;
        currentAiConversationCreatedUtc = saved.CreatedUtc;
        GetAiConversationStore().SetLastActiveConversationId(saved.Id);

        aiOrchestrator.RestoreConversationSnapshot(saved);
        CloseAiPopovers(true);
        RefreshHistoryBadgeCount();
    }

    void ShowAiSessionMenu()
    {
        var menu = new ContextMenu();

        var newChat = new MenuItem
        {
            Header = "新对话",
            Icon = UiTheme.BuildStrokeIcon("IconGeoPlus", 14, "IconDefaultBrush")
        };
        newChat.Click += delegate { ResetAiChat(); };
        menu.Items.Add(newChat);

        var historyItem = new MenuItem
        {
            Header = "历史对话",
            Icon = UiTheme.BuildStrokeIcon("IconGeoHistory", 14, "IconDefaultBrush")
        };
        historyItem.Click += delegate { ToggleAiHistory(true); };
        menu.Items.Add(historyItem);

        bool wideNow = false;
        try { wideNow = IsAiPanelWide(); } catch { }
        var widthItem = new MenuItem
        {
            Header = wideNow ? "恢复标准对话宽度" : "展开更宽对话区",
            Icon = UiTheme.BuildStrokeIcon(wideNow ? "IconGeoCollapseWidth" : "IconGeoExpandWidth", 14, "IconDefaultBrush")
        };
        widthItem.Click += delegate { ToggleAiPanelWide(); };
        menu.Items.Add(widthItem);

        var examplesItem = new MenuItem
        {
            Header = "示例指令",
            Icon = UiTheme.BuildStrokeIcon("IconGeoLightbulb", 14, "IconDefaultBrush")
        };
        examplesItem.Click += delegate { ToggleHomeExamples(true); };
        menu.Items.Add(examplesItem);

        var recentItem = new MenuItem
        {
            Header = "最近任务",
            Icon = UiTheme.BuildStrokeIcon("IconGeoClock", 14, "IconDefaultBrush")
        };
        recentItem.Click += delegate { ToggleHomeRecentTasks(true); };
        menu.Items.Add(recentItem);

        menu.Items.Add(new Separator());

        bool online = aiOrchestrator != null && aiOrchestrator.ShouldUseOnline();
        string engineDesc = online
            ? ("引擎状态：在线（" + (string.IsNullOrWhiteSpace(settings != null ? settings.Model : "") ? "已配置" : settings.Model) + "）")
            : "引擎状态：离线引擎（零配置就绪）";
        var statusItem = new MenuItem
        {
            Header = engineDesc,
            Icon = UiTheme.BuildStrokeIcon("IconGeoCheck", 14, "IconDefaultBrush")
        };
        statusItem.Click += delegate { OpenSettings("ai", null); };
        menu.Items.Add(statusItem);

        var aiSettingsItem = new MenuItem
        {
            Header = "AI 设置",
            Icon = UiTheme.BuildStrokeIcon("IconGeoSettings", 14, "IconDefaultBrush")
        };
        aiSettingsItem.Click += delegate { OpenSettings("ai", null); };
        menu.Items.Add(aiSettingsItem);

        if (aiSessionMenuBtn != null)
        {
            menu.PlacementTarget = aiSessionMenuBtn;
            menu.Placement = PlacementMode.Bottom;
        }
        menu.IsOpen = true;
    }

    // ==================== Composer Geometry, Placeholder & Attachments ====================

    void UpdatePlaceholderVisibility()
    {
        if (homeAiPlaceholder == null || homeAiInput == null) return;
        bool hasText = !string.IsNullOrEmpty(homeAiInput.Text);
        homeAiPlaceholder.Visibility = (hasText || isImeComposing) ? Visibility.Collapsed : Visibility.Visible;
        homeAiPlaceholder.Text = lastRenderedEntries.Count > 0 ? "继续输入指令" : "一句话完成任务";
    }

    void UpdateComposerMultilineGeometry()
    {
        if (homeAiInput == null || homeAiBoxBorder == null) return;
        string txt = homeAiInput.Text ?? "";
        int lineCount = 1;
        try { lineCount = Math.Max(1, homeAiInput.LineCount); }
        catch { lineCount = 1; }
        if (lineCount == 1 && (txt.IndexOf('\n') >= 0 || txt.IndexOf('\r') >= 0))
            lineCount = txt.Split('\n').Length;

        bool multiline = lineCount > 1 || homeAiInput.ActualHeight > 32;
        double targetRadius = multiline ? 18 : 19;
        homeAiBoxBorder.CornerRadius = new CornerRadius(targetRadius);
        if (aiAuroraGlow != null) aiAuroraGlow.UpdateCornerRadius(targetRadius);
        homeAiBoxBorder.Padding = multiline
            ? new Thickness(14, 6, 4, 4)
            : new Thickness(14, 3, 4, 3);
        homeAiInput.VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center;
        homeAiInput.VerticalScrollBarVisibility = lineCount >= 5 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
    }

    bool CanSubmitComposerNow()
    {
        if (submitLock) return false;
        string txt = homeAiInput != null ? (homeAiInput.Text ?? "").Trim() : "";
        return txt.Length > 0 || pendingAttachments.Count > 0;
    }

    void SetAiAuroraRunning(bool running, bool pulseOnFinish)
    {
        bool effective = running || aiAuditGlowOverride;
        bool wasActive = aiAuroraActive;
        aiAuroraActive = effective;

        if (aiAuroraGlow != null)
        {
            if (effective)
            {
                aiAuroraGlow.SetActive(true);
            }
            else if (wasActive)
            {
                aiAuroraGlow.SetActive(false);
                if (pulseOnFinish) aiAuroraGlow.PulseComplete();
            }
        }
        if (aiTopShimmerSetActive != null)
        {
            try { aiTopShimmerSetActive(effective); }
            catch { }
        }
    }

    public void SetAuditAiRunningGlow(bool active, string statusText = null)
    {
        aiAuditGlowOverride = active;
        SetAiAuroraRunning(active, false);
        UpdateSendButtonState();
    }

    void UpdateSendButtonState()
    {
        bool busy = IsAiTurnActive || aiAuditGlowOverride;
        bool canSend = CanSubmitComposerNow();

        if (composerSendIconSlot != null)
        {
            if (busy)
                composerSendIconSlot.Child = UiTheme.BuildStopIcon(12, "SendBtnFg");
            else
                composerSendIconSlot.Child = UiTheme.BuildSendArrowIcon(14.5, canSend ? "SendBtnFg" : "SendBtnDisabledFg");
        }

        if (homeSendBtn != null)
        {
            homeSendBtn.IsEnabled = busy || canSend;
            homeSendBtn.ToolTip = busy ? "停止当前任务" : (canSend ? "发送 (Enter)" : "输入指令或添加附件后发送");
            AutomationProperties.SetName(homeSendBtn, busy ? "停止当前任务" : "发送指令");
        }

        if (busy && !aiAuroraActive)
            SetAiAuroraRunning(true, false);
        else if (!busy && aiAuroraActive)
            SetAiAuroraRunning(false, true);
    }

    void PickAttachmentsForComposer()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "设计稿与图片 (*.pdf;*.ai;*.png;*.jpg;*.jpeg;*.webp)|*.pdf;*.ai;*.png;*.jpg;*.jpeg;*.webp|PDF / AI 文件 (*.pdf;*.ai)|*.pdf;*.ai|图片文件 (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp|所有文件 (*.*)|*.*",
            Multiselect = true,
            Title = "选择要交给 AI 处理的文件或图片"
        };
        if (dlg.ShowDialog(win) == true)
            AttachFilesToAiComposer(dlg.FileNames);
    }

    public void AttachFilesToAiComposer(string[] paths)
    {
        if (paths == null || paths.Length == 0) return;

        rejectedAttachments.Clear();
        for (int i = 0; i < paths.Length; i++)
        {
            string raw = paths[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;

            string normalized = raw.Trim();
            try { normalized = System.IO.Path.GetFullPath(normalized); }
            catch { }

            string reason;
            if (!ValidateAttachmentPath(normalized, out reason))
            {
                string displayName = System.IO.Path.GetFileName(normalized);
                if (string.IsNullOrEmpty(displayName)) displayName = normalized;
                rejectedAttachments.Add(new RejectedAttachmentInfo { Name = displayName, Reason = reason });
                continue;
            }

            if (!pendingAttachments.Any(delegate(string x) { return string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase); }))
            {
                pendingAttachments.Add(normalized);
            }
        }

        RebuildComposerAttachments();
        UpdateSendButtonState();
        FocusAiInput();
    }

    static bool ValidateAttachmentPath(string path, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(path))
        {
            reason = "路径为空";
            return false;
        }

        if (Directory.Exists(path))
        {
            try
            {
                string[] pdfs = Directory.GetFiles(path, "*.pdf");
                if (pdfs.Length == 0)
                {
                    reason = "文件夹内没有 PDF 文件";
                    return false;
                }
                return true;
            }
            catch
            {
                reason = "无法读取该文件夹";
                return false;
            }
        }

        if (!File.Exists(path))
        {
            reason = "文件不存在或已移动";
            return false;
        }

        string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
        if (ext != ".pdf" && ext != ".ai" && ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".webp" && ext != ".bmp")
        {
            reason = string.IsNullOrEmpty(ext)
                ? "暂不支持无扩展名文件，请使用 PDF、AI 或图片文件"
                : ("暂不支持 " + ext + " 格式，请使用 PDF、AI 或常见图片格式");
            return false;
        }

        return true;
    }

    void RebuildComposerAttachments()
    {
        if (aiAttachmentsHost != null)
        {
            aiAttachmentsHost.Children.Clear();
            if (pendingAttachments.Count == 0)
            {
                attachmentsExpanded = false;
                aiAttachmentsHost.Visibility = Visibility.Collapsed;
            }
            else
            {
                aiAttachmentsHost.Visibility = Visibility.Visible;
                int visibleCount = (!attachmentsExpanded && pendingAttachments.Count > 2) ? 2 : pendingAttachments.Count;
                for (int i = 0; i < visibleCount; i++)
                {
                    string filePath = pendingAttachments[i];
                    AiAttachment att = AiAttachment.FromPath(filePath);
                    aiAttachmentsHost.Children.Add(BuildCompactAttachmentRow(att, delegate
                    {
                        pendingAttachments.Remove(filePath);
                        RebuildComposerAttachments();
                        UpdateSendButtonState();
                    }));
                }

                if (pendingAttachments.Count > 2)
                {
                    int hidden = pendingAttachments.Count - 2;
                    var toggleBtn = new Button
                    {
                        Height = 24,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Padding = new Thickness(8, 0, 8, 0),
                        Margin = new Thickness(34, 2, 0, 0),
                        FontSize = 11.5,
                        Cursor = Cursors.Hand,
                        FocusVisualStyle = null,
                        Content = attachmentsExpanded ? "收起附件列表" : ("+ 还有 " + hidden + " 个文件（展开全部）")
                    };
                    ApplyStyleIfFound(toggleBtn, "GhostButtonCompact");
                    toggleBtn.Click += delegate
                    {
                        attachmentsExpanded = !attachmentsExpanded;
                        RebuildComposerAttachments();
                    };
                    aiAttachmentsHost.Children.Add(toggleBtn);
                }
            }
        }

        if (aiRejectedHost != null)
        {
            aiRejectedHost.Children.Clear();
            if (rejectedAttachments.Count == 0)
            {
                aiRejectedHost.Visibility = Visibility.Collapsed;
            }
            else
            {
                aiRejectedHost.Visibility = Visibility.Visible;
                var box = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 6, 6, 6),
                    Margin = new Thickness(34, 0, 0, 0)
                };
                box.SetResourceReference(Border.BackgroundProperty, "DangerSoftBrush");

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var st = new StackPanel();
                for (int i = 0; i < rejectedAttachments.Count; i++)
                {
                    var item = rejectedAttachments[i];
                    var t = new TextBlock
                    {
                        Text = AiAttachment.FormatMiddleEllipsis(item.Name, 18) + "：" + item.Reason,
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap
                    };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                    st.Children.Add(t);
                }
                Grid.SetColumn(st, 0);
                g.Children.Add(st);

                var dismiss = new Button
                {
                    Width = 20,
                    Height = 20,
                    Padding = new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Content = UiTheme.BuildStrokeIcon("IconGeoClose", 10, "DangerBrush"),
                    ToolTip = "关闭提示"
                };
                dismiss.Click += delegate
                {
                    rejectedAttachments.Clear();
                    RebuildComposerAttachments();
                };
                Grid.SetColumn(dismiss, 1);
                g.Children.Add(dismiss);

                box.Child = g;
                aiRejectedHost.Children.Add(box);
            }
        }
    }

    Border BuildCompactAttachmentRow(AiAttachment att, Action onRemove)
    {
        var rowBorder = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(9, 4, 4, 4),
            Margin = new Thickness(34, 0, 0, 4),
            ToolTip = att.Path
        };
        rowBorder.SetResourceReference(Border.BackgroundProperty, "UserMessageBg");

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = UiTheme.BuildStrokeIcon(att.IsDirectory ? "IconGeoFolder" : "IconGeoDocument", 13, "IconDefaultBrush");
        icon.Margin = new Thickness(0, 0, 7, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var nameTxt = new TextBlock
        {
            Text = AiAttachment.FormatMiddleEllipsis(att.DisplayName, 22),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(nameTxt, 1);
        g.Children.Add(nameTxt);

        if (!string.IsNullOrEmpty(att.SizeText))
        {
            var sizeTxt = new TextBlock
            {
                Text = att.SizeText,
                FontSize = 11,
                Margin = new Thickness(6, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            sizeTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetColumn(sizeTxt, 2);
            g.Children.Add(sizeTxt);
        }

        var rm = new Button
        {
            Width = 20,
            Height = 20,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            Content = UiTheme.BuildStrokeIcon("IconGeoClose", 10, "IconDefaultBrush"),
            ToolTip = "移除附件"
        };
        AutomationProperties.SetName(rm, "移除附件 " + att.DisplayName);
        rm.Click += delegate { if (onRemove != null) onRemove(); };
        Grid.SetColumn(rm, 3);
        g.Children.Add(rm);

        rowBorder.Child = g;
        return rowBorder;
    }

    // ==================== Atomic Submission & Unified Routing ====================

    async Task SubmitFromUnifiedComposerAsync()
    {
        if (homeAiInput == null || submitLock || aiTurnCts != null)
            return;

        string rawDraft = homeAiInput.Text ?? "";
        string trimmed = rawDraft.Trim();
        var fileSnapshot = new List<string>(pendingAttachments);

        if (string.IsNullOrEmpty(trimmed) && fileSnapshot.Count == 0)
            return;

        // Atomic lock synchronously before any await (prevents double-submit on fast clicks / Enter)
        submitLock = true;
        CloseAiPopovers(false);

        homeAiInput.Text = "";
        pendingAttachments.Clear();
        rejectedAttachments.Clear();
        RebuildComposerAttachments();
        UpdatePlaceholderVisibility();
        UpdateComposerMultilineGeometry();
        UpdateSendButtonState();

        bool accepted = false;
        try
        {
            await SubmitHomeAiPromptAsync(trimmed, fileSnapshot);
            accepted = true;
        }
        catch (Exception ex)
        {
            accepted = false;
            HandleFailedDraftRestore(rawDraft, fileSnapshot, ex.GetBaseException().Message);
        }
        finally
        {
            submitLock = false;
            UpdateSendButtonState();
            if (accepted && IsCompactMode)
                FocusAiInput();
        }
    }

    void HandleFailedDraftRestore(string originalText, List<string> originalFiles, string reason)
    {
        bool userTypedNewDraft = (homeAiInput != null && !string.IsNullOrEmpty(homeAiInput.Text))
            || pendingAttachments.Count > 0;

        if (!userTypedNewDraft)
        {
            if (homeAiInput != null)
            {
                homeAiInput.Text = originalText ?? "";
                homeAiInput.CaretIndex = homeAiInput.Text.Length;
            }
            if (originalFiles != null && originalFiles.Count > 0)
            {
                for (int i = 0; i < originalFiles.Count; i++)
                {
                    if (!pendingAttachments.Contains(originalFiles[i]))
                        pendingAttachments.Add(originalFiles[i]);
                }
                RebuildComposerAttachments();
            }
            UpdatePlaceholderVisibility();
            UpdateComposerMultilineGeometry();
            UpdateSendButtonState();
            UiFeedback.ToastError("提交失败，已为你恢复草稿：" + reason, win);
        }
        else
        {
            lastFailedDraftText = originalText ?? "";
            lastFailedDraftFiles = originalFiles != null ? new List<string>(originalFiles) : new List<string>();
            UiFeedback.ShowToast(
                "提交失败（已保留你的新草稿）：" + reason,
                "error",
                0,
                "复制原指令",
                delegate
                {
                    try { Clipboard.SetText(lastFailedDraftText ?? ""); }
                    catch { }
                },
                win);
        }
    }

    /// <summary>
    /// Unified single entry point for empty-state and active-chat AI submission (and automated tests).
    /// Preserves exact 6.0-flash signature while implementing Section 03 routing table & narrow-pane pairing.
    /// </summary>
    public async Task<IToolTaskSession> SubmitHomeAiPromptAsync(string text, IList<string> attachments = null)
    {
        WireOrchestratorOnce();

        string trimmed = (text ?? "").Trim();
        List<string> fileList = NormalizeUniquePaths(attachments);
        if (string.IsNullOrEmpty(trimmed) && fileList.Count == 0)
            return null;

        userScrolledUp = false;

        // 1. Check pending 1-file proof follow-up FIRST!
        if (!string.IsNullOrEmpty(pendingProofFirstFile))
        {
            List<string> newProofFiles = FilterProofFiles(fileList);
            if (newProofFiles.Count > 0)
            {
                List<string> combined = new List<string>();
                combined.Add(pendingProofFirstFile);
                for (int i = 0; i < newProofFiles.Count; i++)
                {
                    if (!combined.Any(delegate(string x) { return string.Equals(x, newProofFiles[i], StringComparison.OrdinalIgnoreCase); }))
                        combined.Add(newProofFiles[i]);
                }

                string mode = pendingProofMode;
                bool? align = pendingProofAutoAlign;
                bool? ocr = pendingProofUseOcr;

                if (combined.Count < 2)
                {
                    if (aiOrchestrator != null)
                    {
                        aiOrchestrator.AddUserEntry(trimmed, fileList, AiEngineSource.Offline);
                        aiOrchestrator.AddAssistantEntry("这份文件与第一版相同，请再添加另一版不同的 PDF / AI 文件。", AiEngineSource.Offline, false, false);
                    }
                    return null;
                }

                ClearPendingProofFollowUp();

                RecordRecentPromptOnce(trimmed);
                if (aiOrchestrator != null)
                {
                    aiOrchestrator.AddUserEntry(trimmed, fileList, AiEngineSource.Offline);
                    if (combined.Count == 2)
                    {
                        aiOrchestrator.EnqueueProofPairingConfirmation(combined[0], combined[1], mode, align, ocr, null, AiEngineSource.Offline);
                    }
                    else
                    {
                        ShowFileDisambiguationInChat(combined, true, mode, align, ocr);
                    }
                }
                return null;
            }
            else if (trimmed == "取消" || trimmed == "算了" || trimmed == "不要了")
            {
                ClearPendingProofFollowUp();
                if (aiOrchestrator != null)
                {
                    aiOrchestrator.AddUserEntry(trimmed, null, AiEngineSource.Offline);
                    aiOrchestrator.AddAssistantEntry("已取消等待补充另一版文件。", AiEngineSource.Offline, false, false);
                }
                return null;
            }
        }

        AiRoutePlan plan = aiOrchestrator != null
            ? aiOrchestrator.PreviewOfflineRoute(trimmed, fileList)
            : new OfflineIntentRouter().Route(trimmed, fileList.Select(AiAttachment.FromPath).ToList());

        // 2. Direct built-in Help routing (zero online LLM call; stays narrow in Compact mode!)
        if (plan != null && (plan.ActionKind == AiRouteActionKind.Help || !string.IsNullOrEmpty(plan.HelpTopicId)))
        {
            ClearPendingProofFollowUp();
            RecordRecentPromptOnce(trimmed);
            OpenHelp(plan.HelpTopicId);
            return null;
        }

        // 3. Direct Tool Prefill (e.g. "生成 100 个流水码", "生成一批流水码", "文版提取并指定 20 倍")
        if (plan != null && plan.OpenTaskTabDirectly && !string.IsNullOrEmpty(plan.PrefillPluginKey))
        {
            ClearPendingProofFollowUp();
            RecordRecentPromptOnce(trimmed);

            var payload = new ToolPrefillPayload
            {
                PluginKey = plan.PrefillPluginKey,
                SourcePrompt = trimmed,
                Parameters = OutputPathGuard.CloneDictionary(plan.PrefillArgs),
                PrefilledFields = plan.PrefilledFields != null ? new List<string>(plan.PrefilledFields) : new List<string>(),
                MissingFields = plan.MissingFields != null ? new List<string>(plan.MissingFields) : new List<string>(),
                FieldHints = plan.FieldHints != null
                    ? new Dictionary<string, string>(plan.FieldHints, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                AttachedFiles = plan.AttachedFiles != null ? plan.AttachedFiles.ToArray() : fileList.ToArray(),
                AutoRunWhenValid = false,
                OpenNewTask = true
            };

            IToolTaskSession session = CreateNewTask(plan.PrefillPluginKey, payload);
            if (payload.HasMissingFields)
            {
                string firstKey = payload.MissingFields[0];
                string hint;
                if (payload.FieldHints == null || !payload.FieldHints.TryGetValue(firstKey, out hint) || string.IsNullOrWhiteSpace(hint))
                    hint = "缺少必填参数，请补齐后再执行";
                UiFeedback.ToastWarning(hint, win);
            }
            else
            {
                string toolName = ResolvePluginDisplayName(plan.PrefillPluginKey);
                UiFeedback.ToastSuccess("已新建预填参数的「" + toolName + "」任务", win);
            }
            return session;
        }

        // 4. Direct Pure Navigation ("打开流水码", "打开文版提取", "打开包装校验")
        if (plan != null && (plan.ActionKind == AiRouteActionKind.Navigate
            || (plan.Matched && plan.Steps.Count == 1
                && string.Equals(plan.Steps[0].ToolName, "workspace_navigate", StringComparison.OrdinalIgnoreCase))))
        {
            ClearPendingProofFollowUp();
            RecordRecentPromptOnce(trimmed);
            object targetObj;
            if (plan.Steps.Count > 0 && plan.Steps[0].Args != null
                && plan.Steps[0].Args.TryGetValue("pluginKey", out targetObj) && targetObj != null)
            {
                string targetKey = targetObj.ToString();
                if (string.Equals(targetKey, "help", StringComparison.OrdinalIgnoreCase))
                {
                    OpenHelp(HelpTopicIds.QuickStart);
                    return null;
                }
                if (string.Equals(targetKey, "home", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(targetKey, "ai", StringComparison.OrdinalIgnoreCase))
                {
                    SelectPage("home");
                    return null;
                }
                return OpenOrFocusTool(targetKey);
            }
        }

        // 5. Proof Need Files (0 or 1 file): stay in narrow pane, keep file 1!
        if (plan != null && plan.ActionKind == AiRouteActionKind.ProofNeedFiles)
        {
            RecordRecentPromptOnce(trimmed);
            if (!string.IsNullOrEmpty(plan.ProofOldFile))
            {
                pendingProofFirstFile = plan.ProofOldFile;
                pendingProofMode = plan.ProofMode ?? "standard";
                pendingProofAutoAlign = plan.ProofAutoAlign;
                pendingProofUseOcr = plan.ProofUseOcr;
            }
            if (aiOrchestrator != null)
            {
                aiOrchestrator.AddUserEntry(trimmed, fileList, AiEngineSource.Offline);
                aiOrchestrator.AddAssistantEntry(
                    string.IsNullOrEmpty(plan.ReplyText) ? "请再添加另一版文件。" : plan.ReplyText,
                    AiEngineSource.Offline,
                    false,
                    false);
            }
            return null;
        }

        // 6. Proof Pairing Confirmation (2 real files): stay in narrow pane until "开始校验"!
        if (plan != null && (plan.ActionKind == AiRouteActionKind.ProofPairingConfirm || plan.NeedsProofPairing))
        {
            ClearPendingProofFollowUp();
            RecordRecentPromptOnce(trimmed);
            if (aiOrchestrator != null)
            {
                aiOrchestrator.AddUserEntry(trimmed, fileList, AiEngineSource.Offline);
                aiOrchestrator.EnqueueProofPairingConfirmation(
                    plan.ProofOldFile,
                    plan.ProofNewFile,
                    plan.ProofMode,
                    plan.ProofAutoAlign,
                    plan.ProofUseOcr,
                    null,
                    AiEngineSource.Offline);
            }
            return null;
        }

        // 7. Disambiguate Files (>2 files or attachments-only): stay in narrow pane, let user choose!
        if (plan != null && plan.ActionKind == AiRouteActionKind.DisambiguateFiles)
        {
            ClearPendingProofFollowUp();
            RecordRecentPromptOnce(trimmed);
            if (aiOrchestrator != null)
            {
                aiOrchestrator.AddUserEntry(trimmed, fileList, AiEngineSource.Offline);
                List<string> candidates = plan.CandidateFiles != null && plan.CandidateFiles.Count > 0
                    ? plan.CandidateFiles
                    : fileList;
                bool preferProof = !string.IsNullOrEmpty(trimmed) && (trimmed.Contains("对比") || trimmed.Contains("校验") || trimmed.Contains("包装"));
                ShowFileDisambiguationInChat(candidates, preferProof, plan.ProofMode, plan.ProofAutoAlign, plan.ProofUseOcr);
            }
            return null;
        }

        // 8. General multi-step orchestration or online/offline conversation (single AiOrchestrator call — records prompt once inside orchestrator!)
        ClearPendingProofFollowUp();
        await RunOrchestratorTurnAsync(trimmed, fileList);
        return null;
    }

    async Task RunOrchestratorTurnAsync(string trimmed, IList<string> fileList)
    {
        if (aiOrchestrator == null) return;
        if (aiTurnCts != null) return;

        aiTurnCts = new CancellationTokenSource();
        SetAiAuroraRunning(true, false);
        UpdateSendButtonState();
        RefreshWork();

        bool wasCancelled = false;
        try
        {
            await aiOrchestrator.SendUserMessageAsync(trimmed, fileList, aiTurnCts.Token);
            if (settings != null && !string.IsNullOrWhiteSpace(trimmed))
            {
                try { settings.Save(); } catch { }
            }
        }
        catch (OperationCanceledException)
        {
            wasCancelled = true;
            UiFeedback.ToastInfo("已停止本次请求", win);
        }
        finally
        {
            if (aiTurnCts != null)
            {
                aiTurnCts.Dispose();
                aiTurnCts = null;
            }
            FlushPendingStreamRender();
            SaveCurrentAiConversation(true);
            SetAiAuroraRunning(false, !wasCancelled);
            UpdateSendButtonState();
            RefreshComposerEngineBadge();
            RefreshWork();
        }
    }

    async Task ApproveConfirmationFromUiAsync(string confirmationId)
    {
        if (aiOrchestrator == null || string.IsNullOrEmpty(confirmationId)) return;
        if (aiTurnCts != null) return;

        aiTurnCts = new CancellationTokenSource();
        SetAiAuroraRunning(true, false);
        UpdateSendButtonState();
        RefreshWork();
        bool wasCancelled = false;
        try
        {
            await aiOrchestrator.ApproveConfirmationAsync(confirmationId, aiTurnCts.Token);
        }
        catch (OperationCanceledException)
        {
            wasCancelled = true;
            UiFeedback.ToastInfo("已停止当前任务", win);
        }
        catch (Exception ex)
        {
            wasCancelled = true;
            UiFeedback.ToastError("执行失败：" + ex.GetBaseException().Message, win);
        }
        finally
        {
            if (aiTurnCts != null)
            {
                aiTurnCts.Dispose();
                aiTurnCts = null;
            }
            SaveCurrentAiConversation(true);
            SetAiAuroraRunning(false, !wasCancelled);
            UpdateSendButtonState();
            RefreshWork();
        }
    }

    void ShowFileDisambiguationInChat(List<string> paths, bool preferProof, string mode, bool? align, bool? ocr)
    {
        if (aiOrchestrator == null || paths == null || paths.Count == 0) return;

        AiChoicePayload choice = new AiChoicePayload();
        choice.PreferProofSelection = preferProof;
        choice.ProofMode = string.IsNullOrEmpty(mode) ? "standard" : mode;
        choice.ProofAutoAlign = align;
        choice.ProofUseOcr = ocr;
        for (int i = 0; i < paths.Count; i++)
            choice.Files.Add(AiAttachment.FromPath(paths[i]));

        if (preferProof && paths.Count > 2)
        {
            choice.Title = "请选择要对比的旧版和新版";
            choice.Summary = "共保留 " + paths.Count + " 份文件，选定后可核对并开始校验。";
        }
        else if (paths.Count == 1)
        {
            choice.Title = "请选择如何处理这份文件";
            choice.Summary = AiAttachment.FormatMiddleEllipsis(choice.Files[0].DisplayName, 26);
        }
        else
        {
            choice.Title = "请选择要使用的工具";
            choice.Summary = "已附带 " + paths.Count + " 个文件，可在下方选择工具或指定新旧顺序。";
        }

        aiOrchestrator.AddChoiceEntry(choice, AiEngineSource.Offline);
    }

    void ClearPendingProofFollowUp()
    {
        pendingProofFirstFile = null;
        pendingProofMode = "standard";
        pendingProofAutoAlign = null;
        pendingProofUseOcr = null;
    }

    void RecordRecentPromptOnce(string trimmed)
    {
        if (settings == null || string.IsNullOrWhiteSpace(trimmed)) return;
        try
        {
            settings.AddRecentPrompt(trimmed, 10);
            settings.Save();
        }
        catch { }
    }

    static List<string> NormalizeUniquePaths(IList<string> raw)
    {
        var list = new List<string>();
        if (raw == null) return list;
        for (int i = 0; i < raw.Count; i++)
        {
            string p = raw[i];
            if (string.IsNullOrWhiteSpace(p)) continue;
            string cleaned = p.Trim();
            if (!list.Any(delegate(string x) { return string.Equals(x, cleaned, StringComparison.OrdinalIgnoreCase); }))
                list.Add(cleaned);
        }
        return list;
    }

    static List<string> FilterProofFiles(IList<string> paths)
    {
        var list = new List<string>();
        if (paths == null) return list;
        for (int i = 0; i < paths.Count; i++)
        {
            string p = paths[i];
            if (string.IsNullOrWhiteSpace(p) || Directory.Exists(p)) continue;
            string ext = (System.IO.Path.GetExtension(p) ?? "").ToLowerInvariant();
            if (ext == ".pdf" || ext == ".ai")
                list.Add(p);
        }
        return list;
    }

    public void ResetAiChat()
    {
        // Section 03: Reset affects ONLY current conversation (never clears RecentTasks/RecentPrompts or open tools).
        // If running, confirm stop or cancel reset!
        if (IsAiTurnActive)
        {
            bool stopAndReset = UiFeedback.Confirm(
                win,
                "当前对话正在运行",
                "是否停止当前 AI 任务并开始新对话？（已打开的工具任务不受影响）",
                "停止并新建",
                "继续当前任务",
                false);
            if (!stopAndReset)
                return;
            CancelActiveAiTurn();
        }

        // Persist current non-empty conversation BEFORE starting a fresh conversation (NEVER lose chat history!)
        SaveCurrentAiConversation(false);
        try { GetAiConversationStore().SetLastActiveConversationId(""); } catch { }
        currentAiConversationId = Guid.NewGuid().ToString("N");
        currentAiConversationTitle = "";
        currentAiConversationCreatedUtc = "";

        ClearPendingProofFollowUp();
        if (aiStreamRenderTimer != null) aiStreamRenderTimer.Stop();
        pendingStreamEntry = null;
        if (aiOrchestrator != null) aiOrchestrator.ResetConversation();
        lastRenderedEntries.Clear();
        entryWidgets.Clear();
        expandedThinkingIds.Clear();
        expandedStepDetailIds.Clear();
        resolvedQuickOptionEntries.Clear();
        responsiveMarkdownTables.Clear();
        if (chatMessagesPanel != null) chatMessagesPanel.Children.Clear();
        userScrolledUp = false;
        if (scrollToBottomBtn != null) scrollToBottomBtn.Visibility = Visibility.Collapsed;
        CloseAiPopovers(false);
        RefreshHistoryBadgeCount();
        RefreshAiStageMode();
        UpdateSendButtonState();
        FocusAiInput();
    }

    public void SetAuditHeroText(string text, bool showCaret)
    {
        // Preserved for UiAudit compatibility.
    }

    // ==================== Stage Switching & Smart Scroll ====================

    void RefreshAiStageMode()
    {
        bool hasChat = lastRenderedEntries.Count > 0;
        if (emptyTopPanel != null) emptyTopPanel.Visibility = hasChat ? Visibility.Collapsed : Visibility.Visible;
        if (emptyBreathingSpace != null) emptyBreathingSpace.Visibility = hasChat ? Visibility.Collapsed : Visibility.Visible;
        if (chatHeaderBar != null) chatHeaderBar.Visibility = hasChat ? Visibility.Visible : Visibility.Collapsed;
        if (chatFeedContainer != null) chatFeedContainer.Visibility = hasChat ? Visibility.Visible : Visibility.Collapsed;
        UpdatePlaceholderVisibility();
    }

    void OnAiChatScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (aiChatScroll == null || scrollToBottomBtn == null) return;
        double scrollable = aiChatScroll.ScrollableHeight;
        if (scrollable <= 4)
        {
            userScrolledUp = false;
            scrollToBottomBtn.Visibility = Visibility.Collapsed;
            return;
        }

        double distFromBottom = scrollable - aiChatScroll.VerticalOffset;
        if (distFromBottom > 56)
        {
            userScrolledUp = true;
            scrollToBottomBtn.Visibility = Visibility.Visible;
        }
        else if (distFromBottom <= 20)
        {
            userScrolledUp = false;
            scrollToBottomBtn.Visibility = Visibility.Collapsed;
        }
    }

    void UpdateChatBubbleMaxWidths()
    {
        if (chatMessagesPanel == null || homeViewRoot == null) return;
        double contentW = Math.Max(220, homeViewRoot.ActualWidth - 24);
        double maxUserW = Math.Max(180, Math.Floor(contentW * 0.86));
        for (int i = 0; i < chatMessagesPanel.Children.Count; i++)
        {
            FrameworkElement fe = chatMessagesPanel.Children[i] as FrameworkElement;
            if (fe != null && object.Equals(fe.Tag, "UserBubble"))
                fe.MaxWidth = maxUserW;
        }
    }

    // ==================== Chat Feed Rendering (02-AI对话.png) ====================

    void OnAiOrchestratorUpdated(AiTurnUpdate update)
    {
        if (update == null) return;
        if (update.Kind == AiTurnUpdateKind.ConversationReset)
        {
            if (aiStreamRenderTimer != null) aiStreamRenderTimer.Stop();
            pendingStreamEntry = null;
            lastRenderedEntries.Clear();
            entryWidgets.Clear();
            expandedThinkingIds.Clear();
            expandedStepDetailIds.Clear();
            resolvedQuickOptionEntries.Clear();
            responsiveMarkdownTables.Clear();
            if (chatMessagesPanel != null) chatMessagesPanel.Children.Clear();
            userScrolledUp = false;
            if (scrollToBottomBtn != null) scrollToBottomBtn.Visibility = Visibility.Collapsed;
            RefreshAiStageMode();
            UpdateSendButtonState();
            return;
        }
        if (update.Kind == AiTurnUpdateKind.ConversationRestored)
        {
            if (aiStreamRenderTimer != null) aiStreamRenderTimer.Stop();
            pendingStreamEntry = null;
            lastRenderedEntries.Clear();
            entryWidgets.Clear();
            expandedThinkingIds.Clear();
            expandedStepDetailIds.Clear();
            resolvedQuickOptionEntries.Clear();
            responsiveMarkdownTables.Clear();
            if (aiOrchestrator != null)
            {
                IList<AiChatEntry> all = aiOrchestrator.Entries;
                for (int i = 0; i < all.Count; i++)
                    lastRenderedEntries.Add(all[i]);
            }
            RebuildAllRenderedEntries();
            userScrolledUp = false;
            if (scrollToBottomBtn != null) scrollToBottomBtn.Visibility = Visibility.Collapsed;
            RefreshAiStageMode();
            UpdateSendButtonState();
            if (aiChatScroll != null) aiChatScroll.ScrollToEnd();
            return;
        }
        if (update.Kind == AiTurnUpdateKind.BusyChanged)
        {
            SetAiAuroraRunning(update.IsBusy, !update.IsBusy);
            UpdateSendButtonState();
            RefreshComposerEngineBadge();
            RefreshWork();
            return;
        }
        if (update.Kind == AiTurnUpdateKind.StatusChanged)
        {
            return;
        }
        if (update.Kind == AiTurnUpdateKind.StreamingUpdated)
        {
            if (update.Entry != null)
            {
                pendingStreamEntry = update.Entry;
                if (aiStreamRenderTimer != null)
                {
                    if (!aiStreamRenderTimer.IsEnabled)
                        aiStreamRenderTimer.Start();
                }
                else
                {
                    UpsertChatEntry(update.Entry);
                }
            }
            return;
        }
        if (update.Entry != null)
        {
            if (pendingStreamEntry != null && pendingStreamEntry.Id == update.Entry.Id)
            {
                if (aiStreamRenderTimer != null) aiStreamRenderTimer.Stop();
                pendingStreamEntry = null;
            }
            UpsertChatEntry(update.Entry);
        }
    }

    void RebuildAllRenderedEntries()
    {
        if (chatMessagesPanel == null || lastRenderedEntries.Count == 0) return;
        chatMessagesPanel.Children.Clear();
        entryWidgets.Clear();
        responsiveMarkdownTables.Clear();
        for (int i = 0; i < lastRenderedEntries.Count; i++)
        {
            AiChatEntry entry = lastRenderedEntries[i];
            FrameworkElement widget = BuildChatEntryWidget(entry);
            entryWidgets[entry.Id] = widget;
            chatMessagesPanel.Children.Add(widget);
        }
    }

    void UpsertChatEntry(AiChatEntry entry)
    {
        if (chatMessagesPanel == null || entry == null) return;

        int existingIdx = lastRenderedEntries.FindIndex(delegate(AiChatEntry e) { return e.Id == entry.Id; });
        FrameworkElement widget = BuildChatEntryWidget(entry);

        if (existingIdx >= 0)
        {
            lastRenderedEntries[existingIdx] = entry;
            FrameworkElement old;
            if (entryWidgets.TryGetValue(entry.Id, out old))
            {
                int visualIdx = chatMessagesPanel.Children.IndexOf(old);
                if (visualIdx >= 0)
                {
                    chatMessagesPanel.Children.RemoveAt(visualIdx);
                    chatMessagesPanel.Children.Insert(visualIdx, widget);
                }
                else
                {
                    chatMessagesPanel.Children.Add(widget);
                }
            }
            else
            {
                chatMessagesPanel.Children.Add(widget);
            }
        }
        else
        {
            lastRenderedEntries.Add(entry);
            chatMessagesPanel.Children.Add(widget);
        }

        entryWidgets[entry.Id] = widget;
        RefreshAiStageMode();

        // Never hijack scroll if user intentionally scrolled up to read!
        if (aiChatScroll != null)
        {
            if (!userScrolledUp)
                aiChatScroll.ScrollToEnd();
            else if (scrollToBottomBtn != null)
                scrollToBottomBtn.Visibility = Visibility.Visible;
        }
    }

    FrameworkElement BuildChatEntryWidget(AiChatEntry entry)
    {
        if (entry.Role == ChatMessageRole.User) return BuildUserBubble(entry);
        if (entry.CardKind == AiCardKind.ToolTrace) return BuildToolTraceRow(entry);
        if (entry.CardKind == AiCardKind.Choice) return BuildChoiceCard(entry);
        if (entry.CardKind == AiCardKind.Confirmation)
        {
            if (entry.Confirmation != null && entry.Confirmation.IsProofPairing)
                return BuildProofPairingCard(entry);
            return BuildConfirmationCard(entry);
        }
        if (entry.CardKind == AiCardKind.Progress) return BuildProgressCard(entry);
        if (entry.CardKind == AiCardKind.Result) return BuildResultCard(entry);
        if (entry.CardKind == AiCardKind.Error) return BuildErrorCard(entry);
        return BuildAssistantMessage(entry);
    }

    FrameworkElement BuildUserBubble(AiChatEntry entry)
    {
        double contentW = homeViewRoot != null && homeViewRoot.ActualWidth > 80
            ? (homeViewRoot.ActualWidth - 24)
            : 288;
        double maxW = Math.Max(180, Math.Floor(contentW * 0.86));

        var wrap = new StackPanel
        {
            Tag = "UserBubble",
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 10),
            MaxWidth = maxW
        };

        if (entry.Attachments != null && entry.Attachments.Count > 0)
        {
            var attStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < entry.Attachments.Count; i++)
            {
                AiAttachment att = entry.Attachments[i];
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 0, 0, 3),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    ToolTip = att.Path
                };
                chip.SetResourceReference(Border.BackgroundProperty, "UserMessageBg");
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var ic = UiTheme.BuildStrokeIcon(att.IsDirectory ? "IconGeoFolder" : "IconGeoDocument", 12, "IconDefaultBrush");
                ic.Margin = new Thickness(0, 0, 5, 0);
                row.Children.Add(ic);
                var t = new TextBlock
                {
                    Text = AiAttachment.FormatMiddleEllipsis(att.DisplayName, 24),
                    FontSize = 11.5
                };
                t.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                row.Children.Add(t);
                chip.Child = row;
                attStack.Children.Add(chip);
            }
            wrap.Children.Add(attStack);
        }

        // Refined right-aligned user bubble (crisp R=10 architectural frame + hairline border + airy typography)
        var bubble = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        bubble.SetResourceReference(Border.BackgroundProperty, "UserMessageBg");
        bubble.SetResourceReference(Border.BorderBrushProperty, "UserMessageBorderBrush");
        RenderOptions.SetClearTypeHint(bubble, ClearTypeHint.Enabled);

        var txt = new TextBlock
        {
            Text = entry.Text ?? "",
            FontSize = 13,
            FontWeight = FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19.5
        };
        txt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        bubble.Child = txt;
        wrap.Children.Add(bubble);
        return wrap;
    }

    FrameworkElement BuildAssistantMessage(AiChatEntry entry)
    {
        // Unified Live Assistant Turn Card:
        // Zone 1: Live/Collapsible Thinking Block
        // Zone 2: Live Operation Steps Timeline (spinner -> check/alert + timing + details + thumbnails + actions)
        // Zone 3: Live Streaming Markdown Answer -> Copy/Regenerate footer when complete
        var stack = new StackPanel { Margin = new Thickness(0, 6, 4, 14) };

        bool hasThinking = !string.IsNullOrWhiteSpace(entry.ThinkingContent);
        bool hasSteps = entry.OperationSteps != null && entry.OperationSteps.Count > 0;
        bool hasText = !string.IsNullOrWhiteSpace(entry.Text);

        // Initial connecting indicator when live turn just started and no tokens/steps arrived yet
        if (entry.IsStreaming && !hasThinking && !hasSteps && !hasText)
        {
            var initRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 4)
            };
            var sp = UiFeedback.CreateSpinner(13, "IconPrimaryBrush", 1.7);
            sp.Margin = new Thickness(0, 0, 8, 0);
            initRow.Children.Add(sp);

            var lbl = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.LiveStatusText) ? "正在连接在线模型…" : entry.LiveStatusText,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            initRow.Children.Add(lbl);
            stack.Children.Add(initRow);
            return stack;
        }

        // Zone 1 + Zone 2: Unified Vertical Execution Trace Timeline (Thinking header + Tool steps on one continuous hairline rail)
        if (hasThinking || hasSteps)
        {
            stack.Children.Add(BuildExecutionTraceTimeline(entry, hasThinking, hasSteps, hasText));
        }

        // Zone 3: Streaming / Final Native WPF Markdown Answer
        if (hasText)
        {
            var mdRoot = BuildMarkdownContent(entry.Text, entry.IsStreaming);
            stack.Children.Add(mdRoot);
        }

        // Zone 4: Interactive Quick-Reply Option Buttons (e.g. Packaging Design directions)
        if (!entry.IsStreaming && entry.QuickOptions != null && entry.QuickOptions.Count > 0)
        {
            stack.Children.Add(BuildQuickOptionsBlock(entry));
        }

        // Live phase footer while still streaming after thinking/steps started
        if (entry.IsStreaming)
        {
            bool anyStepRunning = false;
            if (hasSteps)
            {
                for (int i = 0; i < entry.OperationSteps.Count; i++)
                {
                    if (entry.OperationSteps[i] != null && entry.OperationSteps[i].IsRunning)
                    {
                        anyStepRunning = true;
                        break;
                    }
                }
            }
            if (!anyStepRunning && !entry.IsThinkingLive)
            {
                var liveFoot = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 6, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var sp = UiFeedback.CreateSpinner(11, "IconPrimaryBrush", 1.5);
                sp.Margin = new Thickness(0, 0, 6, 0);
                liveFoot.Children.Add(sp);
                var stTxt = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(entry.LiveStatusText) ? "正在生成回复…" : entry.LiveStatusText,
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center
                };
                stTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                liveFoot.Children.Add(stTxt);
                stack.Children.Add(liveFoot);
            }
        }
        else if (hasText)
        {
            // Subtle compact utility bar (Copy reply + Regenerate when source prompt exists)
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0)
            };
            string capturedRaw = entry.Text ?? "";
            var copyBtn = new Button
            {
                Height = 22,
                Padding = new Thickness(6, 0, 7, 0),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                ToolTip = "复制完整回复"
            };
            ApplyStyleIfFound(copyBtn, "GhostButtonCompact");
            var copyInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var copyIc = UiTheme.BuildStrokeIcon("IconGeoCopy", 11, "IconMutedBrush");
            copyIc.Margin = new Thickness(0, 0, 4, 0);
            copyInner.Children.Add(copyIc);
            var copyLbl = new TextBlock { Text = "复制", FontSize = 11 };
            copyLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            copyInner.Children.Add(copyLbl);
            copyBtn.Content = copyInner;
            copyBtn.Click += delegate
            {
                try
                {
                    Clipboard.SetText(capturedRaw);
                    UiFeedback.ToastSuccess("已复制回复内容", win);
                }
                catch { }
            };
            footer.Children.Add(copyBtn);

            if (!string.IsNullOrWhiteSpace(entry.SourceUserPrompt))
            {
                string regenPrompt = entry.SourceUserPrompt;
                List<string> regenFiles = entry.SourceUserAttachments != null
                    ? new List<string>(entry.SourceUserAttachments)
                    : new List<string>();
                var regenBtn = new Button
                {
                    Height = 22,
                    Padding = new Thickness(6, 0, 7, 0),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    ToolTip = "重新生成这条回答"
                };
                ApplyStyleIfFound(regenBtn, "GhostButtonCompact");
                var regenInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var regenIc = UiTheme.BuildStrokeIcon("IconGeoReset", 11, "IconMutedBrush");
                regenIc.Margin = new Thickness(0, 0, 4, 0);
                regenInner.Children.Add(regenIc);
                var regenLbl = new TextBlock { Text = "重新生成", FontSize = 11 };
                regenLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                regenInner.Children.Add(regenLbl);
                regenBtn.Content = regenInner;
                regenBtn.Click += async delegate
                {
                    if (!IsAiTurnActive)
                        await SubmitHomeAiPromptAsync(regenPrompt, regenFiles);
                };
                footer.Children.Add(regenBtn);
            }

            stack.Children.Add(footer);
        }

        if (entry.ShowExampleHints || entry.ShowSettingsAction)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (entry.ShowExampleHints)
            {
                string[] quickExamples = new string[]
                {
                    "帮我生成一个长300宽200高60的厂用双壁飞机盒",
                    "看看我现在的界面",
                    "生成 100 个流水码",
                    "帮我对比这两版包装"
                };
                for (int i = 0; i < quickExamples.Length; i++)
                {
                    string ex = quickExamples[i];
                    var exBtn = new Button
                    {
                        Content = ex,
                        Margin = new Thickness(0, 0, 6, 6),
                        FontSize = 12,
                        Cursor = Cursors.Hand
                    };
                    ApplyStyleIfFound(exBtn, "SecondaryButtonCompact");
                    exBtn.Click += delegate
                    {
                        FillComposerDraft(ex);
                        FocusAiInput();
                    };
                    actions.Children.Add(exBtn);
                }
            }
            if (entry.ShowSettingsAction)
            {
                var setBtn = new Button
                {
                    Content = "配置 AI 连接",
                    Margin = new Thickness(0, 0, 6, 6),
                    FontSize = 12,
                    Cursor = Cursors.Hand
                };
                ApplyStyleIfFound(setBtn, "GhostButtonCompact");
                setBtn.Click += delegate { OpenSettings("ai", null); };
                actions.Children.Add(setBtn);
            }
            stack.Children.Add(actions);
        }

        return stack;
    }

    FrameworkElement BuildQuickOptionsBlock(AiChatEntry entry)
    {
        string entryId = entry != null && !string.IsNullOrEmpty(entry.Id) ? entry.Id : "";
        string chosenLabel = null;
        bool isResolved = !string.IsNullOrEmpty(entryId)
            && resolvedQuickOptionEntries.TryGetValue(entryId, out chosenLabel);

        var container = new StackPanel
        {
            Margin = new Thickness(0, 10, 0, 2)
        };
        RenderOptions.SetClearTypeHint(container, ClearTypeHint.Enabled);

        var captionTxt = new TextBlock
        {
            Text = isResolved ? ("已选择：" + chosenLabel) : "快捷选择方向",
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 0, 6),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        captionTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        container.Children.Add(captionTxt);

        var wrap = new WrapPanel
        {
            Name = "AiQuickOptionsPanel"
        };
        RenderOptions.SetClearTypeHint(wrap, ClearTypeHint.Enabled);

        double maxBtnWidth = Math.Max(200.0, GetMarkdownAvailableWidth());
        List<Button> cardButtons = new List<Button>();

        for (int i = 0; i < entry.QuickOptions.Count; i++)
        {
            AiQuickOption opt = entry.QuickOptions[i];
            if (opt == null)
                continue;
            string label = !string.IsNullOrWhiteSpace(opt.Label)
                ? opt.Label.Trim()
                : (opt.ReplyText ?? "").Trim();
            string reply = !string.IsNullOrWhiteSpace(opt.ReplyText)
                ? opt.ReplyText.Trim()
                : label;
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(reply))
                continue;

            var lblTxt = new TextBlock
            {
                Text = label,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };

            var btn = new Button
            {
                Content = lblTxt,
                Margin = new Thickness(0, 0, 6, 6),
                MaxWidth = maxBtnWidth,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                ToolTip = !string.IsNullOrWhiteSpace(opt.Detail) ? opt.Detail.Trim() : reply
            };
            ApplyStyleIfFound(btn, opt.IsPrimary ? "PrimaryButtonCompact" : "SecondaryButtonCompact");
            RenderOptions.SetClearTypeHint(btn, ClearTypeHint.Enabled);
            AutomationProperties.SetName(btn, "快捷方案：" + label);

            if (isResolved)
            {
                btn.IsEnabled = false;
                btn.Opacity = string.Equals(chosenLabel, label, StringComparison.Ordinal) ? 0.85 : 0.5;
            }

            string capturedLabel = label;
            string capturedReply = reply;
            Button capturedBtn = btn;
            btn.Click += async delegate
            {
                if (IsAiTurnActive)
                    return;
                if (!string.IsNullOrEmpty(entryId) && resolvedQuickOptionEntries.ContainsKey(entryId))
                    return;

                if (!string.IsNullOrEmpty(entryId))
                    resolvedQuickOptionEntries[entryId] = capturedLabel;

                captionTxt.Text = "已选择：" + capturedLabel;
                for (int bIdx = 0; bIdx < cardButtons.Count; bIdx++)
                {
                    Button other = cardButtons[bIdx];
                    other.IsEnabled = false;
                    other.Opacity = ReferenceEquals(other, capturedBtn) ? 0.85 : 0.5;
                }

                await SubmitHomeAiPromptAsync(capturedReply, null);
            };

            cardButtons.Add(btn);
            wrap.Children.Add(btn);
        }

        container.Children.Add(wrap);
        return container;
    }

    private enum TimelineNodeKind
    {
        ThinkingDone,
        ThinkingLive,
        Running,
        Success,
        Warning,
        Error,
        Neutral
    }

    FrameworkElement BuildExecutionTraceTimeline(AiChatEntry entry, bool hasThinking, bool hasSteps, bool hasFollowingText)
    {
        var timeline = new StackPanel
        {
            Name = "AiExecutionTimeline",
            Margin = new Thickness(0, 2, 0, hasFollowingText ? 10 : 2)
        };
        RenderOptions.SetClearTypeHint(timeline, ClearTypeHint.Enabled);

        List<AiOperationStep> validSteps = new List<AiOperationStep>();
        if (hasSteps && entry.OperationSteps != null)
        {
            for (int i = 0; i < entry.OperationSteps.Count; i++)
            {
                if (entry.OperationSteps[i] != null)
                    validSteps.Add(entry.OperationSteps[i]);
            }
        }

        if (hasThinking)
        {
            timeline.Children.Add(BuildThinkingTimelineRow(entry, validSteps.Count));
        }

        for (int i = 0; i < validSteps.Count; i++)
        {
            bool isFirstRow = !hasThinking && i == 0;
            bool isLastRow = (i == validSteps.Count - 1);
            timeline.Children.Add(BuildOperationStepTimelineRow(validSteps[i], isFirstRow, isLastRow));
        }

        return timeline;
    }

    FrameworkElement BuildThinkingTimelineRow(AiChatEntry entry, int stepCount)
    {
        string entryId = entry.Id ?? "";
        bool hasSteps = stepCount > 0;
        bool expanded = expandedThinkingIds.Contains(entryId) || entry.IsThinkingLive;

        var rowGrid = new Grid
        {
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Rail column (x center = 9.5px; header height=23 at Top=2 -> node center Y = 13.5, nodeTop = 6.0)
        var railCol = new Grid
        {
            Width = 19,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var lowerRail = new System.Windows.Shapes.Rectangle
        {
            Width = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 14, 0, hasSteps ? 0 : 6),
            SnapsToDevicePixels = true,
            Visibility = (hasSteps || expanded) ? Visibility.Visible : Visibility.Collapsed
        };
        lowerRail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineRailBrush");
        railCol.Children.Add(lowerRail);

        FrameworkElement anchorNode = BuildTimelineStatusNode(
            entry.IsThinkingLive ? TimelineNodeKind.ThinkingLive : TimelineNodeKind.ThinkingDone,
            6.0);
        Panel.SetZIndex(anchorNode, 2);
        railCol.Children.Add(anchorNode);
        Grid.SetColumn(railCol, 0);
        rowGrid.Children.Add(railCol);

        // Content column
        var contentStack = new StackPanel
        {
            Margin = new Thickness(7, 0, 0, hasSteps ? 6 : 2)
        };

        var headerBtn = new Button
        {
            Margin = new Thickness(-5, 2, 0, 0),
            Height = 23,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(headerBtn, "TimelineHeaderRowButton");
        if (headerBtn.Style == null)
        {
            headerBtn.Background = Brushes.Transparent;
            headerBtn.BorderThickness = new Thickness(0);
        }

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var titleTxt = new TextBlock
        {
            Text = entry.IsThinkingLive ? "正在思考" : "思考过程",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleTxt.SetResourceReference(TextBlock.ForegroundProperty, entry.IsThinkingLive ? "TextPrimaryBrush" : "TextSecondaryBrush");
        leftGroup.Children.Add(titleTxt);

        if (entry.ThinkingDurationMs >= 100)
        {
            var durTxt = new TextBlock
            {
                Text = (entry.ThinkingDurationMs / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s",
                FontSize = 10.5,
                Margin = new Thickness(6, 0.5, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.78
            };
            durTxt.SetResourceReference(TextBlock.FontFamilyProperty, "UiMonoFontFamily");
            durTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            leftGroup.Children.Add(durTxt);
        }

        var chevHost = new Border
        {
            Margin = new Thickness(4, 0.5, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        chevHost.Child = UiTheme.BuildStrokeIcon(expanded ? "IconGeoChevronDown" : "IconGeoChevronRight", 10, "IconMutedBrush");
        leftGroup.Children.Add(chevHost);

        Grid.SetColumn(leftGroup, 0);
        headerGrid.Children.Add(leftGroup);

        if (hasSteps)
        {
            var countTxt = new TextBlock
            {
                Text = stepCount + " 步",
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.72
            };
            countTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetColumn(countTxt, 1);
            headerGrid.Children.Add(countTxt);
        }

        headerBtn.Content = headerGrid;
        contentStack.Children.Add(headerBtn);

        var bodyBorder = new Border
        {
            Margin = new Thickness(0, 5, 5, 2),
            Padding = new Thickness(9, 6, 9, 6),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Visibility = expanded ? Visibility.Visible : Visibility.Collapsed
        };
        bodyBorder.SetResourceReference(Border.BackgroundProperty, "TimelineDetailSurfaceBg");
        bodyBorder.SetResourceReference(Border.BorderBrushProperty, "TimelineMediaBorderBrush");
        RenderOptions.SetClearTypeHint(bodyBorder, ClearTypeHint.Enabled);

        var bodyTxt = new TextBlock
        {
            Text = entry.ThinkingContent ?? "",
            FontSize = 11.5,
            LineHeight = 18,
            TextWrapping = TextWrapping.Wrap
        };
        bodyTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        if (entry.IsThinkingLive)
        {
            var liveThinkScroll = new ScrollViewer
            {
                MaxHeight = 150,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = bodyTxt
            };
            RenderOptions.SetClearTypeHint(liveThinkScroll, ClearTypeHint.Enabled);
            liveThinkScroll.Loaded += delegate { liveThinkScroll.ScrollToEnd(); };
            bodyBorder.Child = liveThinkScroll;
        }
        else
        {
            bodyBorder.Child = bodyTxt;
        }
        contentStack.Children.Add(bodyBorder);

        headerBtn.Click += delegate
        {
            bool next = bodyBorder.Visibility != Visibility.Visible;
            bodyBorder.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
            chevHost.Child = UiTheme.BuildStrokeIcon(next ? "IconGeoChevronDown" : "IconGeoChevronRight", 10, "IconMutedBrush");
            if (!hasSteps)
                lowerRail.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
            if (next)
            {
                expandedThinkingIds.Add(entryId);
                AnimateTimelineReveal(bodyBorder);
            }
            else
            {
                expandedThinkingIds.Remove(entryId);
            }
        };

        Grid.SetColumn(contentStack, 1);
        rowGrid.Children.Add(contentStack);
        return rowGrid;
    }

    FrameworkElement BuildOperationStepTimelineRow(AiOperationStep step, bool isFirstRow, bool isLastRow)
    {
        string stepId = step.Id ?? Guid.NewGuid().ToString("N");
        string label = !string.IsNullOrWhiteSpace(step.DisplayLabel)
            ? step.DisplayLabel
            : AiOrchestrator.GetToolDisplayLabel(step.ToolName);
        string durText = !step.IsRunning ? FormatTimelineDuration(step.DurationMs, 30) : "";

        bool hasDetails = !string.IsNullOrWhiteSpace(step.ArgsSummary) || !string.IsNullOrWhiteSpace(step.ResultSummary);
        bool showDetails = expandedStepDetailIds.Contains(stepId) || step.IsError;
        bool hasRunningArgs = step.IsRunning && !string.IsNullOrWhiteSpace(step.ArgsSummary);
        bool hasThumb = !string.IsNullOrWhiteSpace(step.ThumbnailPath) && File.Exists(step.ThumbnailPath);

        bool canFocusTask = !step.IsRunning && (
            (!string.IsNullOrEmpty(step.TargetTaskId) && IsTaskOpen(step.TargetTaskId))
            || (!string.IsNullOrEmpty(step.NavigateKey) && !string.Equals(step.NavigateKey, "home", StringComparison.OrdinalIgnoreCase)));
        bool hasOutputFolder = !step.IsRunning && !string.IsNullOrEmpty(step.OutputFolder) && Directory.Exists(step.OutputFolder);
        bool hasReportPath = !step.IsRunning && !string.IsNullOrEmpty(step.ReportPath) && File.Exists(step.ReportPath);
        bool hasActions = canFocusTask || hasOutputFolder || hasReportPath;

        bool hasPersistentSubContent = hasRunningArgs || hasThumb || hasActions;

        // Exact odd-pixel vertical rhythm:
        // First row:  top=2, header=23 -> nodeCenterY=13.5, nodeTop=6,  lowerRailTop=14
        // Other rows: hairline(1)+gap(5)=6, header=23 -> nodeCenterY=17.5, nodeTop=10, upperRailH=18, lowerRailTop=18
        double nodeTop = isFirstRow ? 6.0 : 10.0;
        double lowerRailTop = isFirstRow ? 14.0 : 18.0;

        var rowGrid = new Grid
        {
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Column 0: Continuous 1px vertical hairline rail + circular status node
        var railCol = new Grid
        {
            Width = 19,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        if (!isFirstRow)
        {
            var upperRail = new System.Windows.Shapes.Rectangle
            {
                Width = 1,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true
            };
            upperRail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineRailBrush");
            railCol.Children.Add(upperRail);
        }

        var lowerRail = new System.Windows.Shapes.Rectangle
        {
            Width = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, lowerRailTop, 0, isLastRow ? 6 : 0),
            SnapsToDevicePixels = true,
            Visibility = (!isLastRow || hasPersistentSubContent || (hasDetails && !step.IsRunning && showDetails))
                ? Visibility.Visible
                : Visibility.Collapsed
        };
        lowerRail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineRailBrush");
        railCol.Children.Add(lowerRail);

        TimelineNodeKind nodeKind = step.IsRunning
            ? TimelineNodeKind.Running
            : (step.IsError
                ? TimelineNodeKind.Error
                : (step.IsWaitingConfirmation ? TimelineNodeKind.Warning : TimelineNodeKind.Success));
        FrameworkElement statusNode = BuildTimelineStatusNode(nodeKind, nodeTop);
        Panel.SetZIndex(statusNode, 2);
        railCol.Children.Add(statusNode);

        Grid.SetColumn(railCol, 0);
        rowGrid.Children.Add(railCol);

        // Column 1: Lightweight horizontal branch row (no boxed cards!)
        var contentStack = new StackPanel
        {
            Margin = new Thickness(7, 0, 0, isLastRow ? 4 : 6)
        };

        if (!isFirstRow)
        {
            var sep = new System.Windows.Shapes.Rectangle
            {
                Height = 1,
                Margin = new Thickness(0, 0, 5, 5),
                SnapsToDevicePixels = true
            };
            sep.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineSeparatorBrush");
            contentStack.Children.Add(sep);
        }

        var hdrBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Margin = new Thickness(-5, isFirstRow ? 2 : 0, 0, 0),
            Padding = new Thickness(5, 0, 0, 0),
            Height = 23
        };
        hdrBorder.MouseEnter += delegate { hdrBorder.SetResourceReference(Border.BackgroundProperty, "TimelineRowHoverBg"); };
        hdrBorder.MouseLeave += delegate { hdrBorder.Background = Brushes.Transparent; };

        var hdrGrid = new Grid();
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Title + muted duration (title trims gracefully without ever cutting off duration)
        var titleCluster = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleCluster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleCluster.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string titleText = step.IsRunning
            ? (!string.IsNullOrWhiteSpace(step.ProgressText) ? step.ProgressText : ("正在" + label + "…"))
            : label;
        var titleTxt = new TextBlock
        {
            Text = titleText,
            FontSize = 12.5,
            FontWeight = step.IsRunning ? FontWeights.Medium : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = titleText
        };
        titleTxt.SetResourceReference(TextBlock.ForegroundProperty, step.IsError ? "DangerBrush" : "TextPrimaryBrush");
        Grid.SetColumn(titleTxt, 0);
        titleCluster.Children.Add(titleTxt);

        if (!string.IsNullOrEmpty(durText))
        {
            var durTxt = new TextBlock
            {
                Text = durText,
                FontSize = 10.5,
                Margin = new Thickness(6, 0.5, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.75
            };
            durTxt.SetResourceReference(TextBlock.FontFamilyProperty, "UiMonoFontFamily");
            durTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetColumn(durTxt, 1);
            titleCluster.Children.Add(durTxt);
        }

        Grid.SetColumn(titleCluster, 0);
        hdrGrid.Children.Add(titleCluster);

        Border detailCard = null;
        if (hasDetails && !step.IsRunning)
        {
            detailCard = BuildTimelineDetailCard(step.ArgsSummary, step.ResultSummary, showDetails);

            var toggleBtn = new Button
            {
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                Content = showDetails ? "收起" : "详情"
            };
            ApplyStyleIfFound(toggleBtn, "TimelineMicroButton");
            if (toggleBtn.Style == null)
                ApplyStyleIfFound(toggleBtn, "GhostButtonCompact");

            Border capturedDetail = detailCard;
            toggleBtn.Click += delegate
            {
                bool next = capturedDetail.Visibility != Visibility.Visible;
                capturedDetail.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
                toggleBtn.Content = next ? "收起" : "详情";
                if (isLastRow)
                    lowerRail.Visibility = (hasPersistentSubContent || next) ? Visibility.Visible : Visibility.Collapsed;
                if (next)
                {
                    expandedStepDetailIds.Add(stepId);
                    AnimateTimelineReveal(capturedDetail);
                }
                else
                {
                    expandedStepDetailIds.Remove(stepId);
                }
            };
            Grid.SetColumn(toggleBtn, 1);
            hdrGrid.Children.Add(toggleBtn);
        }

        hdrBorder.Child = hdrGrid;
        contentStack.Children.Add(hdrBorder);

        if (hasRunningArgs)
        {
            var runArg = new TextBlock
            {
                Text = step.ArgsSummary,
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 5, 2),
                TextWrapping = TextWrapping.Wrap
            };
            runArg.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            contentStack.Children.Add(runArg);
        }

        if (detailCard != null)
        {
            contentStack.Children.Add(detailCard);
        }

        // Studio-matted compact media artifact card (combines thumbnail + metadata + inline action micro-links cleanly!)
        List<Button> stepActionLinks = new List<Button>();
        if (hasActions)
        {
            if (canFocusTask)
            {
                string tid = step.TargetTaskId;
                string nav = step.NavigateKey;
                stepActionLinks.Add(MakeTimelineActionLink("IconGeoExternal", hasThumb ? "查看" : "查看任务", delegate
                {
                    if (!string.IsNullOrEmpty(tid) && IsTaskOpen(tid)) ActivateTaskById(tid);
                    else if (!string.IsNullOrEmpty(nav)) OpenOrFocusTool(nav);
                }));
            }
            if (hasOutputFolder)
            {
                string outDir = step.OutputFolder;
                stepActionLinks.Add(MakeTimelineActionLink("IconGeoFolder", hasThumb ? "目录" : "打开目录", delegate { Launch(outDir); }));
            }
            if (hasReportPath)
            {
                string rpt = step.ReportPath;
                stepActionLinks.Add(MakeTimelineActionLink("IconGeoDocument", hasThumb ? "报告" : "查看报告", delegate { Launch(rpt); }));
            }
        }

        bool mediaRendered = false;
        if (hasThumb)
        {
            FrameworkElement mediaCard = BuildTimelineMediaArtifactCard(step.ThumbnailPath, label, stepActionLinks);
            if (mediaCard != null)
            {
                mediaCard.Margin = new Thickness(0, 5, 5, 2);
                contentStack.Children.Add(mediaCard);
                mediaRendered = true;
            }
        }

        if (!mediaRendered && stepActionLinks.Count > 0)
        {
            var actions = new WrapPanel { Margin = new Thickness(-5, 2, 0, 0) };
            for (int aIdx = 0; aIdx < stepActionLinks.Count; aIdx++)
                actions.Children.Add(stepActionLinks[aIdx]);
            contentStack.Children.Add(actions);
        }

        Grid.SetColumn(contentStack, 1);
        rowGrid.Children.Add(contentStack);
        return rowGrid;
    }

    static string FormatTimelineDuration(long durationMs, long minMs)
    {
        if (durationMs < minMs)
            return "";
        if (durationMs >= 1000)
            return (durationMs / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s";
        return durationMs + "ms";
    }

    static FrameworkElement BuildTimelineStatusNode(TimelineNodeKind kind, double topMargin)
    {
        var host = new Grid
        {
            Width = 15,
            Height = 15,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, topMargin, 0, 0),
            UseLayoutRounding = false,
            SnapsToDevicePixels = false
        };

        // Crisp background halo cleanly masks the 1px vertical hairline behind the node
        double haloSize = (kind == TimelineNodeKind.ThinkingDone || kind == TimelineNodeKind.ThinkingLive || kind == TimelineNodeKind.Running)
            ? 15.0
            : 11.0;
        var halo = new System.Windows.Shapes.Ellipse
        {
            Width = haloSize,
            Height = haloSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        halo.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineNodeBg");
        host.Children.Add(halo);

        if (kind == TimelineNodeKind.ThinkingLive)
        {
            host.Children.Add(UiFeedback.CreateSpinner(11, "TimelineNodeStrokeRunning", 1.4));
            return host;
        }
        if (kind == TimelineNodeKind.ThinkingDone)
        {
            host.Children.Add(UiTheme.BuildStrokeIcon("IconGeoSparkleSmall", 11.5, "TimelineNodeStrokeNeutral", 1.3));
            return host;
        }
        if (kind == TimelineNodeKind.Running)
        {
            host.Children.Add(UiFeedback.CreateSpinner(11, "TimelineNodeStrokeRunning", 1.4));
            return host;
        }

        if (kind == TimelineNodeKind.Success)
        {
            // Ultra-restrained architectural 7.5px monochrome graphite-silver hollow ring (Linear / Antigravity grade)
            var ring = new System.Windows.Shapes.Ellipse
            {
                Width = 7.5,
                Height = 7.5,
                StrokeThickness = 1.45,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TimelineNodeStrokeSuccess");
            ring.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineNodeBg");
            host.Children.Add(ring);
            return host;
        }

        if (kind == TimelineNodeKind.Error || kind == TimelineNodeKind.Warning)
        {
            string dotBrush = kind == TimelineNodeKind.Error ? "TimelineNodeStrokeDanger" : "TimelineNodeStrokeWarning";
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, dotBrush);
            host.Children.Add(dot);
            return host;
        }

        var neutralRing = new System.Windows.Shapes.Ellipse
        {
            Width = 7,
            Height = 7,
            StrokeThickness = 1.35,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        neutralRing.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TimelineNodeStrokeNeutral");
        neutralRing.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineNodeBg");
        host.Children.Add(neutralRing);
        return host;
    }

    Border BuildTimelineDetailCard(string argsSummary, string resultSummary, bool visible)
    {
        var card = new Border
        {
            Margin = new Thickness(0, 5, 5, 2),
            Padding = new Thickness(9, 6, 9, 6),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Visibility = visible ? Visibility.Visible : Visibility.Collapsed
        };
        card.SetResourceReference(Border.BackgroundProperty, "TimelineDetailSurfaceBg");
        card.SetResourceReference(Border.BorderBrushProperty, "TimelineMediaBorderBrush");
        RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);

        var body = new StackPanel();
        if (!string.IsNullOrWhiteSpace(argsSummary))
        {
            var argLine = new TextBlock
            {
                Text = "参数：" + argsSummary,
                FontSize = 11,
                LineHeight = 16.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, string.IsNullOrWhiteSpace(resultSummary) ? 0 : 4)
            };
            argLine.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            body.Children.Add(argLine);
        }
        if (!string.IsNullOrWhiteSpace(resultSummary))
        {
            var resLine = BuildFormattedTextBlock(resultSummary, 11.5, FontWeights.Normal, 17.5, "TextSecondaryBrush");
            body.Children.Add(resLine);
        }

        card.Child = body;
        return card;
    }

    static bool TryReadImagePixelDimensions(string imagePath, out int pxW, out int pxH)
    {
        pxW = 0;
        pxH = 0;
        try
        {
            using (var fs = File.OpenRead(imagePath))
            {
                BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                if (dec != null && dec.Frames != null && dec.Frames.Count > 0)
                {
                    pxW = dec.Frames[0].PixelWidth;
                    pxH = dec.Frames[0].PixelHeight;
                    return pxW > 0 && pxH > 0;
                }
            }
        }
        catch { }
        return false;
    }

    static string FormatTimelineArtifactTitle(string imagePath, string fallbackLabel)
    {
        string rawName = "";
        try { rawName = System.IO.Path.GetFileNameWithoutExtension(imagePath) ?? ""; } catch { }
        string lower = rawName.ToLowerInvariant();
        if (lower.Contains("retouch")) return "精修产品图";
        if (lower.Contains("flat") || lower.Contains("pack") || lower.Contains("artwork")) return "包装平面稿";
        if (lower.Contains("dieline")) return "刀线预览图";
        if (lower.Contains("diff") || lower.Contains("proof")) return "校验差异图";
        if (lower.Contains("vision") || lower.Contains("workspace") || lower.Contains("screen")) return "界面状态截图";
        if (!string.IsNullOrWhiteSpace(rawName) && !rawName.StartsWith("_", StringComparison.Ordinal) && rawName.Length <= 22)
            return rawName;
        return !string.IsNullOrWhiteSpace(fallbackLabel) ? fallbackLabel : "生成预览";
    }

    FrameworkElement BuildTimelineMediaArtifactCard(string imagePath, string stepLabel, List<Button> actionLinks)
    {
        var bmp = LoadThumbnailSafe(imagePath, 220);
        if (bmp == null)
            return null;

        int origW, origH;
        if (!TryReadImagePixelDimensions(imagePath, out origW, out origH))
        {
            origW = bmp.PixelWidth;
            origH = bmp.PixelHeight;
        }
        string ext = "";
        try { ext = (System.IO.Path.GetExtension(imagePath) ?? "").TrimStart('.').ToUpperInvariant(); } catch { }
        string metaText = (origW > 0 && origH > 0)
            ? (origW + "×" + origH + (string.IsNullOrEmpty(ext) ? "" : (" · " + ext)))
            : (string.IsNullOrEmpty(ext) ? "图片预览" : (ext + " 预览"));

        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            SnapsToDevicePixels = true
        };
        card.SetResourceReference(Border.BackgroundProperty, "TimelineMediaCardBg");
        card.SetResourceReference(Border.BorderBrushProperty, "TimelineMediaBorderBrush");
        RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);
        card.MouseEnter += delegate { card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong"); };
        card.MouseLeave += delegate { card.SetResourceReference(Border.BorderBrushProperty, "TimelineMediaBorderBrush"); };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Compact studio-matted thumbnail well (neutral recessed backing + subtle dim scrim on bright paper in dark mode)
        var wellGrid = new Grid
        {
            Width = 60,
            Height = 46,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = new Image
        {
            Source = bmp,
            MaxWidth = 54,
            MaxHeight = 40,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = UiTheme.IsDark ? 0.90 : 1.0
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        wellGrid.Children.Add(img);

        if (UiTheme.IsDark)
        {
            // Subtle architectural scrim over bright product shots so stark white paper never glares on obsidian
            var scrim = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(20, 12, 12, 16)),
                IsHitTestVisible = false
            };
            wellGrid.Children.Add(scrim);
        }

        var thumbWell = new Border
        {
            Width = 62,
            Height = 48,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            ToolTip = "点击查看大图：" + imagePath,
            Child = wellGrid
        };
        thumbWell.SetResourceReference(Border.BackgroundProperty, "TimelineMediaWellBg");
        thumbWell.SetResourceReference(Border.BorderBrushProperty, "TimelineMediaBorderBrush");
        string capPath = imagePath;
        thumbWell.MouseLeftButtonDown += delegate { Launch(capPath); };
        Grid.SetColumn(thumbWell, 0);
        grid.Children.Add(thumbWell);

        // Right metadata + quiet inline action micro-links (compact horizontal title+meta or 2-line layout)
        var metaGrid = new Grid
        {
            Margin = new Thickness(9, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerStack = new StackPanel
        {
            Cursor = Cursors.Hand,
            ToolTip = "点击查看大图：" + imagePath
        };
        headerStack.MouseLeftButtonDown += delegate { Launch(capPath); };

        var titleTxt = new TextBlock
        {
            Text = FormatTimelineArtifactTitle(imagePath, stepLabel),
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        headerStack.Children.Add(titleTxt);

        var dimTxt = new TextBlock
        {
            Text = metaText,
            FontSize = 10,
            Margin = new Thickness(0, 1, 0, 0),
            Opacity = 0.72,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        dimTxt.SetResourceReference(TextBlock.FontFamilyProperty, "UiMonoFontFamily");
        dimTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        headerStack.Children.Add(dimTxt);

        Grid.SetRow(headerStack, 0);
        metaGrid.Children.Add(headerStack);

        if (actionLinks != null && actionLinks.Count > 0)
        {
            var actions = new WrapPanel { Margin = new Thickness(-5, 2, 0, -2) };
            for (int i = 0; i < actionLinks.Count; i++)
                actions.Children.Add(actionLinks[i]);
            Grid.SetRow(actions, 1);
            metaGrid.Children.Add(actions);
        }

        Grid.SetColumn(metaGrid, 1);
        grid.Children.Add(metaGrid);
        card.Child = grid;
        return card;
    }

    Button MakeTimelineActionLink(string iconGeoKey, string label, Action onClick)
    {
        var btn = new Button
        {
            Margin = new Thickness(0, 0, 4, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null
        };
        ApplyStyleIfFound(btn, "TimelineActionLinkButton");
        if (btn.Style == null)
            ApplyStyleIfFound(btn, "GhostButtonCompact");

        var inner = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(iconGeoKey))
        {
            var ic = UiTheme.BuildStrokeIcon(iconGeoKey, 11, "IconMutedBrush", 1.35);
            ic.Margin = new Thickness(0, 0, 4, 0);
            ic.VerticalAlignment = VerticalAlignment.Center;
            inner.Children.Add(ic);
        }
        var lbl = new TextBlock
        {
            Text = label ?? "",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        inner.Children.Add(lbl);
        btn.Content = inner;
        btn.Click += delegate { if (onClick != null) onClick(); };
        return btn;
    }

    static void AnimateTimelineReveal(UIElement element)
    {
        if (element == null)
            return;
        try
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 1.0;
                return;
            }
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(140)));
            anim.EasingFunction = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            };
            anim.FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop;
            element.Opacity = 1.0;
            element.BeginAnimation(UIElement.OpacityProperty, anim, System.Windows.Media.Animation.HandoffBehavior.SnapshotAndReplace);
        }
        catch
        {
            element.Opacity = 1.0;
        }
    }

    double GetMarkdownAvailableWidth()
    {
        if (aiChatScroll != null && aiChatScroll.ViewportWidth > 80.0)
            return Math.Max(220.0, Math.Floor(aiChatScroll.ViewportWidth - 8.0));
        if (homeViewRoot != null && homeViewRoot.ActualWidth > 80.0)
            return Math.Max(220.0, Math.Floor(homeViewRoot.ActualWidth - 42.0));
        return 296.0;
    }

    void RegisterResponsiveMarkdownTable(ResponsiveMarkdownTableState state)
    {
        if (state == null) return;
        for (int i = responsiveMarkdownTables.Count - 1; i >= 0; i--)
        {
            ResponsiveMarkdownTableState existing = responsiveMarkdownTables[i];
            FrameworkElement card = existing != null && existing.TableCardRef != null
                ? (existing.TableCardRef.Target as FrameworkElement)
                : null;
            if (card == null || (card.Parent == null && VisualTreeHelper.GetParent(card) == null))
                responsiveMarkdownTables.RemoveAt(i);
        }
        responsiveMarkdownTables.Add(state);
    }

    void UpdateResponsiveMarkdownTables()
    {
        if (responsiveMarkdownTables.Count == 0) return;
        double availW = GetMarkdownAvailableWidth();
        for (int i = responsiveMarkdownTables.Count - 1; i >= 0; i--)
        {
            ResponsiveMarkdownTableState st = responsiveMarkdownTables[i];
            FrameworkElement card = st != null && st.TableCardRef != null
                ? (st.TableCardRef.Target as FrameworkElement)
                : null;
            if (card == null || (card.Parent == null && VisualTreeHelper.GetParent(card) == null))
            {
                responsiveMarkdownTables.RemoveAt(i);
                continue;
            }
            ApplyTableResponsiveLayout(st, availW, false);
        }
    }

    void ApplyTableResponsiveLayout(ResponsiveMarkdownTableState st, double availW, bool force)
    {
        if (st == null || st.ColCount <= 0) return;
        ScrollViewer scroller = st.ScrollerRef != null ? (st.ScrollerRef.Target as ScrollViewer) : null;
        Grid grid = st.GridRef != null ? (st.GridRef.Target as Grid) : null;
        TextBlock hintTxt = st.ScrollHintRef != null ? (st.ScrollHintRef.Target as TextBlock) : null;
        if (scroller == null || grid == null) return;

        double targetAvail = Math.Max(200.0, Math.Floor(availW));
        bool needsScroll = st.ColCount > 1 && st.TotalMinWidth > targetAvail + 1.0;

        if (!force && st.LastScrollMode.HasValue && st.LastScrollMode.Value == needsScroll)
        {
            if (!needsScroll && Math.Abs(targetAvail - st.LastAppliedWidth) < 20.0)
                return;
            if (needsScroll && Math.Abs(targetAvail - st.LastAppliedWidth) < 12.0)
                return;
        }

        st.LastScrollMode = needsScroll;
        st.LastAppliedWidth = targetAvail;
        grid.ColumnDefinitions.Clear();

        if (!needsScroll)
        {
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            grid.Width = double.NaN;
            grid.MinWidth = 0.0;
            grid.HorizontalAlignment = HorizontalAlignment.Stretch;

            if (st.ColCount == 1)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            else
            {
                double sumMin = Math.Max(1.0, st.TotalMinWidth);
                double minScale = sumMin > targetAvail ? (targetAvail / sumMin) : 1.0;
                for (int c = 0; c < st.ColCount; c++)
                {
                    double weight = Math.Max(36.0, st.PreferredColWidths[c]);
                    double minW = Math.Floor(st.MinColWidths[c] * minScale);
                    grid.ColumnDefinitions.Add(new ColumnDefinition
                    {
                        Width = new GridLength(weight, GridUnitType.Star),
                        MinWidth = minW
                    });
                }
            }

            if (hintTxt != null)
            {
                string baseMeta = hintTxt.Tag as string;
                hintTxt.Text = baseMeta ?? "";
            }
        }
        else
        {
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            grid.HorizontalAlignment = HorizontalAlignment.Left;

            double totalW = 0.0;
            double[] colWidths = new double[st.ColCount];
            for (int c = 0; c < st.ColCount; c++)
            {
                double w = Math.Max(st.MinColWidths[c], Math.Min(196.0, st.PreferredColWidths[c]));
                colWidths[c] = Math.Ceiling(w);
                totalW += colWidths[c];
            }
            if (totalW < targetAvail)
            {
                double extra = (targetAvail - totalW) / st.ColCount;
                totalW = 0.0;
                for (int c = 0; c < st.ColCount; c++)
                {
                    colWidths[c] = Math.Ceiling(colWidths[c] + extra);
                    totalW += colWidths[c];
                }
            }

            grid.Width = totalW;
            grid.MinWidth = totalW;
            for (int c = 0; c < st.ColCount; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(colWidths[c], GridUnitType.Pixel)
                });
            }

            if (hintTxt != null)
            {
                string baseMeta = hintTxt.Tag as string;
                hintTxt.Text = string.IsNullOrEmpty(baseMeta)
                    ? "可横向滚动（Shift+滚轮）"
                    : (baseMeta + " · 可横向滚动");
            }
        }
    }

    void AttachHorizontalScrollWheelPassthrough(ScrollViewer scroller)
    {
        if (scroller == null) return;
        scroller.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
        {
            if (e.Handled) return;
            bool shiftDown = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            if (shiftDown && scroller.ScrollableWidth > 0.5)
            {
                double step = e.Delta > 0 ? -44.0 : 44.0;
                double next = Math.Max(0.0, Math.Min(scroller.ScrollableWidth, scroller.HorizontalOffset + step));
                scroller.ScrollToHorizontalOffset(next);
                e.Handled = true;
                return;
            }

            if (aiChatScroll != null)
            {
                e.Handled = true;
                var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta);
                forwarded.RoutedEvent = UIElement.MouseWheelEvent;
                forwarded.Source = scroller;
                aiChatScroll.RaiseEvent(forwarded);
            }
        };
    }

    void AttachCopyTextContextMenu(FrameworkElement el, string rawText, string menuLabel)
    {
        if (el == null || string.IsNullOrWhiteSpace(rawText)) return;
        string captured = rawText;
        var menu = new ContextMenu();
        var item = new MenuItem
        {
            Header = string.IsNullOrEmpty(menuLabel) ? "复制此段" : menuLabel,
            Icon = UiTheme.BuildStrokeIcon("IconGeoCopy", 13, "IconDefaultBrush")
        };
        item.Click += delegate
        {
            try
            {
                Clipboard.SetText(captured);
                UiFeedback.ToastSuccess("已复制内容", win);
            }
            catch { }
        };
        menu.Items.Add(item);
        el.ContextMenu = menu;
    }

    static double MeasureMarkdownDisplayUnits(string rawCell)
    {
        if (string.IsNullOrWhiteSpace(rawCell))
            return 0.0;

        List<AiMarkdownInline> inlines = AiMarkdownParser.ParseInlines(rawCell, false);
        if (inlines == null || inlines.Count == 0)
        {
            inlines = new List<AiMarkdownInline>();
            inlines.Add(new AiMarkdownInline(AiMarkdownInlineKind.Text, rawCell));
        }

        double maxUnits = 0.0;
        double curLineUnits = 0.0;
        for (int ti = 0; ti < inlines.Count; ti++)
        {
            AiMarkdownInline tok = inlines[ti];
            if (tok == null || string.IsNullOrEmpty(tok.Text)) continue;
            bool isMono = tok.Kind == AiMarkdownInlineKind.Code || tok.Kind == AiMarkdownInlineKind.BoldCode;
            string part = tok.Text.Replace("\r\n", "\n").Replace("\r", "\n");
            if (isMono) curLineUnits += 0.45;
            for (int i = 0; i < part.Length; i++)
            {
                char ch = part[i];
                if (ch == '\n')
                {
                    if (curLineUnits > maxUnits) maxUnits = curLineUnits;
                    curLineUnits = 0.0;
                    continue;
                }
                if (ch >= 0x2E80)
                    curLineUnits += 1.85;
                else if (isMono)
                    curLineUnits += 1.12;
                else if (ch == 'M' || ch == 'W' || ch == '@' || ch == '%' || ch == '×')
                    curLineUnits += 1.15;
                else if (ch == 'i' || ch == 'l' || ch == 'I' || ch == '.' || ch == ',' || ch == ':' || ch == ';' || ch == ' ')
                    curLineUnits += 0.60;
                else
                    curLineUnits += 0.95;
            }
        }
        if (curLineUnits > maxUnits) maxUnits = curLineUnits;
        return maxUnits;
    }

    static bool IsSeparatorOnlyTableRow(string[] row)
    {
        if (row == null || row.Length == 0) return true;
        bool hasAnyCell = false;
        for (int i = 0; i < row.Length; i++)
        {
            string cell = (row[i] ?? "").Trim();
            if (cell.Length == 0) continue;
            hasAnyCell = true;
            for (int k = 0; k < cell.Length; k++)
            {
                char ch = cell[k];
                if (ch != '-' && ch != ':' && ch != '—' && ch != '–' && ch != ' ' && ch != '\t')
                    return false;
            }
        }
        return hasAnyCell;
    }

    static TextAlignment MapTableAlignment(AiTableAlignment align)
    {
        if (align == AiTableAlignment.Center) return TextAlignment.Center;
        if (align == AiTableAlignment.Right) return TextAlignment.Right;
        return TextAlignment.Left;
    }

    static string FlattenTableCellForCopy(string rawCell)
    {
        if (string.IsNullOrEmpty(rawCell)) return "";
        List<AiMarkdownInline> inlines = AiMarkdownParser.ParseInlines(rawCell, false);
        StringBuilder sb = new StringBuilder(rawCell.Length);
        if (inlines != null && inlines.Count > 0)
        {
            for (int i = 0; i < inlines.Count; i++)
            {
                if (inlines[i] != null && !string.IsNullOrEmpty(inlines[i].Text))
                    sb.Append(inlines[i].Text);
            }
        }
        else
        {
            sb.Append(rawCell);
        }
        return sb.ToString().Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ").Replace('\t', ' ').Trim();
    }

    static string SerializeTableToTsv(List<string[]> rows, int colCount)
    {
        StringBuilder sb = new StringBuilder();
        for (int r = 0; r < rows.Count; r++)
        {
            if (r > 0) sb.Append("\r\n");
            string[] row = rows[r];
            for (int c = 0; c < colCount; c++)
            {
                if (c > 0) sb.Append('\t');
                string val = (row != null && c < row.Length) ? row[c] : "";
                sb.Append(FlattenTableCellForCopy(val));
            }
        }
        return sb.ToString();
    }

    static string SerializeTableToMarkdown(List<string[]> rows, int colCount, bool hasHeader, List<AiTableAlignment> alignments)
    {
        StringBuilder sb = new StringBuilder();
        for (int r = 0; r < rows.Count; r++)
        {
            if (r > 0) sb.Append("\r\n");
            string[] row = rows[r];
            sb.Append("| ");
            for (int c = 0; c < colCount; c++)
            {
                if (c > 0) sb.Append(" | ");
                string val = (row != null && c < row.Length) ? (row[c] ?? "") : "";
                val = val.Replace("\r\n", "<br>").Replace("\r", "<br>").Replace("\n", "<br>").Replace("|", "\\|").Trim();
                sb.Append(val);
            }
            sb.Append(" |");

            if (r == 0 && hasHeader)
            {
                sb.Append("\r\n| ");
                for (int c = 0; c < colCount; c++)
                {
                    if (c > 0) sb.Append(" | ");
                    AiTableAlignment al = (alignments != null && c < alignments.Count) ? alignments[c] : AiTableAlignment.Left;
                    if (al == AiTableAlignment.Center) sb.Append(":---:");
                    else if (al == AiTableAlignment.Right) sb.Append("---:");
                    else sb.Append("---");
                }
                sb.Append(" |");
            }
        }
        return sb.ToString();
    }

    FrameworkElement BuildMarkdownContent(string markdown)
    {
        return BuildMarkdownContent(markdown, false);
    }

    FrameworkElement BuildMarkdownContent(string markdown, bool isStreaming)
    {
        var container = new StackPanel();
        UiTheme.ApplyTypographyToElement(container);
        RenderOptions.SetClearTypeHint(container, ClearTypeHint.Enabled);
        List<AiMarkdownBlock> blocks = AiMarkdownParser.ParseBlocks(markdown, isStreaming);
        if (blocks.Count == 0)
        {
            var fallback = new TextBlock
            {
                Text = markdown ?? "",
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.None,
                LineHeight = 22.5,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                VerticalAlignment = VerticalAlignment.Top
            };
            fallback.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            container.Children.Add(fallback);
            return container;
        }

        for (int i = 0; i < blocks.Count; i++)
        {
            AiMarkdownBlock b = blocks[i];
            bool isFirst = i == 0;
            bool isLast = i == blocks.Count - 1;

            if (b.Kind == AiMarkdownBlockKind.Heading)
            {
                int lvl = b.HeadingLevel <= 0 ? 3 : b.HeadingLevel;
                double fontSize = lvl == 1 ? 16.5 : (lvl == 2 ? 15.0 : (lvl == 3 ? 13.8 : 13.2));
                double lineH = lvl == 1 ? 24.0 : (lvl == 2 ? 22.5 : (lvl == 3 ? 21.0 : 20.5));
                FontWeight weight = lvl <= 3 ? FontWeights.SemiBold : FontWeights.Medium;
                string brushKey = lvl <= 3 ? "TextPrimaryBrush" : "TextSecondaryBrush";
                double topGap = isFirst ? 0.0 : (lvl == 1 ? 16.0 : (lvl == 2 ? 14.0 : (lvl == 3 ? 11.0 : 9.0)));
                double bottomGap = isLast ? 0.0 : (lvl == 1 ? 6.0 : (lvl == 2 ? 5.0 : (lvl == 3 ? 4.0 : 3.0)));

                var hTxt = BuildFormattedTextBlock(b.Text, fontSize, weight, lineH, brushKey, TextAlignment.Left, isStreaming, false);
                AttachCopyTextContextMenu(hTxt, b.Text, "复制标题");

                if (lvl == 1)
                {
                    var hWrap = new StackPanel { Margin = new Thickness(0, topGap, 0, bottomGap) };
                    hWrap.Children.Add(hTxt);
                    var hRule = new Border
                    {
                        Height = 1,
                        Margin = new Thickness(0, 5, 0, 0),
                        Opacity = 0.65,
                        SnapsToDevicePixels = true
                    };
                    hRule.SetResourceReference(Border.BackgroundProperty, "DividerBrush");
                    hWrap.Children.Add(hRule);
                    container.Children.Add(hWrap);
                }
                else
                {
                    hTxt.Margin = new Thickness(0, topGap, 0, bottomGap);
                    container.Children.Add(hTxt);
                }
            }
            else if (b.Kind == AiMarkdownBlockKind.Paragraph)
            {
                var p = BuildFormattedTextBlock(b.Text, 13.5, FontWeights.Normal, 22.5, "TextPrimaryBrush", TextAlignment.Left, isStreaming, false);
                p.Margin = new Thickness(0, 0, 0, isLast ? 0 : 9);
                AttachCopyTextContextMenu(p, b.Text, "复制此段");
                container.Children.Add(p);
            }
            else if (b.Kind == AiMarkdownBlockKind.BulletList)
            {
                var listStack = new StackPanel { Margin = new Thickness(0, isFirst ? 0 : 2, 0, isLast ? 0 : 10) };
                StringBuilder listCopySb = new StringBuilder();
                for (int k = 0; k < b.Items.Count; k++)
                {
                    int indent = (b.ItemIndentLevels != null && k < b.ItemIndentLevels.Count)
                        ? Math.Max(0, Math.Min(3, b.ItemIndentLevels[k]))
                        : 0;
                    double leftIndent = indent * 16.0;

                    var row = new Grid { Margin = new Thickness(leftIndent, k == 0 ? 0 : 5.0, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    UIElement marker;
                    if (indent == 0)
                    {
                        var dot = new Ellipse
                        {
                            Width = 4.5,
                            Height = 4.5,
                            Margin = new Thickness(0, 9.0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Top,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                        dot.SetResourceReference(Shape.FillProperty, "TextMutedBrush");
                        marker = dot;
                    }
                    else if (indent == 1)
                    {
                        var ring = new Ellipse
                        {
                            Width = 4.5,
                            Height = 4.5,
                            StrokeThickness = 1.2,
                            Fill = Brushes.Transparent,
                            Margin = new Thickness(0, 9.0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Top,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                        ring.SetResourceReference(Shape.StrokeProperty, "TextMutedBrush");
                        marker = ring;
                    }
                    else
                    {
                        var sq = new Rectangle
                        {
                            Width = 4.0,
                            Height = 4.0,
                            RadiusX = 0.8,
                            RadiusY = 0.8,
                            Margin = new Thickness(0, 9.2, 0, 0),
                            VerticalAlignment = VerticalAlignment.Top,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                        sq.SetResourceReference(Shape.FillProperty, "TextMutedBrush");
                        marker = sq;
                    }

                    Grid.SetColumn(marker, 0);
                    row.Children.Add(marker);

                    var itemTxt = BuildFormattedTextBlock(b.Items[k], 13.5, FontWeights.Normal, 22.5, "TextPrimaryBrush", TextAlignment.Left, isStreaming, false);
                    Grid.SetColumn(itemTxt, 1);
                    row.Children.Add(itemTxt);

                    listStack.Children.Add(row);

                    if (listCopySb.Length > 0) listCopySb.Append("\r\n");
                    for (int sp = 0; sp < indent; sp++) listCopySb.Append("  ");
                    listCopySb.Append("- ").Append(b.Items[k]);
                }
                AttachCopyTextContextMenu(listStack, listCopySb.ToString(), "复制列表");
                container.Children.Add(listStack);
            }
            else if (b.Kind == AiMarkdownBlockKind.OrderedList)
            {
                var listStack = new StackPanel { Margin = new Thickness(0, isFirst ? 0 : 2, 0, isLast ? 0 : 10) };
                bool hasWideNum = false;
                for (int k = 0; k < b.Items.Count; k++)
                {
                    string numCheck = (b.OrderedNumbers != null && k < b.OrderedNumbers.Count) ? b.OrderedNumbers[k] : ((k + 1) + ".");
                    if (numCheck != null && numCheck.Length >= 3)
                    {
                        hasWideNum = true;
                        break;
                    }
                }
                double numColW = hasWideNum ? 28.0 : 22.0;

                StringBuilder listCopySb = new StringBuilder();
                for (int k = 0; k < b.Items.Count; k++)
                {
                    string num = (b.OrderedNumbers != null && k < b.OrderedNumbers.Count) ? b.OrderedNumbers[k] : ((k + 1) + ".");
                    int indent = (b.ItemIndentLevels != null && k < b.ItemIndentLevels.Count)
                        ? Math.Max(0, Math.Min(3, b.ItemIndentLevels[k]))
                        : 0;
                    double leftIndent = indent * 16.0;

                    var row = new Grid { Margin = new Thickness(leftIndent, k == 0 ? 0 : 5.0, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(numColW) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var numTxt = new TextBlock
                    {
                        Text = num,
                        FontSize = 13.0,
                        FontWeight = FontWeights.Medium,
                        LineHeight = 22.5,
                        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                        TextAlignment = TextAlignment.Right,
                        TextTrimming = TextTrimming.None,
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    numTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    Grid.SetColumn(numTxt, 0);
                    row.Children.Add(numTxt);

                    var itemTxt = BuildFormattedTextBlock(b.Items[k], 13.5, FontWeights.Normal, 22.5, "TextPrimaryBrush", TextAlignment.Left, isStreaming, false);
                    Grid.SetColumn(itemTxt, 1);
                    row.Children.Add(itemTxt);

                    listStack.Children.Add(row);

                    if (listCopySb.Length > 0) listCopySb.Append("\r\n");
                    for (int sp = 0; sp < indent; sp++) listCopySb.Append("  ");
                    listCopySb.Append(num).Append(' ').Append(b.Items[k]);
                }
                AttachCopyTextContextMenu(listStack, listCopySb.ToString(), "复制列表");
                container.Children.Add(listStack);
            }
            else if (b.Kind == AiMarkdownBlockKind.Blockquote)
            {
                var qBorder = new Border
                {
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(12, 7, 10, 7),
                    Margin = new Thickness(0, isFirst ? 0 : 4, 0, isLast ? 0 : 10),
                    CornerRadius = new CornerRadius(0, 8, 8, 0),
                    SnapsToDevicePixels = true
                };
                qBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
                qBorder.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
                RenderOptions.SetClearTypeHint(qBorder, ClearTypeHint.Enabled);
                qBorder.Child = BuildFormattedTextBlock(b.Text, 13.0, FontWeights.Normal, 21.5, "TextSecondaryBrush", TextAlignment.Left, isStreaming, false);
                AttachCopyTextContextMenu(qBorder, b.Text, "复制引用");
                container.Children.Add(qBorder);
            }
            else if (b.Kind == AiMarkdownBlockKind.CodeBlock)
            {
                container.Children.Add(BuildMarkdownCodeBlock(b, isFirst, isLast));
            }
            else if (b.Kind == AiMarkdownBlockKind.Table)
            {
                container.Children.Add(BuildMarkdownTable(b, isFirst, isLast, isStreaming));
            }
            else if (b.Kind == AiMarkdownBlockKind.HorizontalRule)
            {
                var hr = new Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 12, 0, 12),
                    Opacity = 0.75,
                    SnapsToDevicePixels = true
                };
                hr.SetResourceReference(Border.BackgroundProperty, "DividerBrush");
                container.Children.Add(hr);
            }
        }

        return container;
    }

    TextBlock BuildFormattedTextBlock(string rawText, double fontSize, FontWeight baseWeight, double lineHeight, string fgBrushKey)
    {
        return BuildFormattedTextBlock(rawText, fontSize, baseWeight, lineHeight, fgBrushKey, TextAlignment.Left, false, false);
    }

    TextBlock BuildFormattedTextBlock(
        string rawText,
        double fontSize,
        FontWeight baseWeight,
        double lineHeight,
        string fgBrushKey,
        TextAlignment alignment,
        bool isStreaming,
        bool isInHeaderBg)
    {
        var tb = new TextBlock
        {
            FontSize = fontSize,
            FontWeight = baseWeight,
            LineHeight = lineHeight,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.None,
            TextAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, fgBrushKey);

        List<AiMarkdownInline> inlines = AiMarkdownParser.ParseInlines(rawText ?? "", isStreaming);
        if (inlines.Count == 0)
        {
            tb.Text = rawText ?? "";
            return tb;
        }

        FontFamily monoFont = null;
        string codeBgKey = isInHeaderBg ? "SurfaceBg" : "InputBg";

        for (int i = 0; i < inlines.Count; i++)
        {
            AiMarkdownInline tok = inlines[i];
            if (tok == null) continue;

            if (tok.Kind == AiMarkdownInlineKind.Code || tok.Kind == AiMarkdownInlineKind.BoldCode)
            {
                string codeVal = tok.Text ?? "";
                if (codeVal.Length == 0) continue;
                if (monoFont == null) monoFont = UiTheme.ResolveMonoFontFamily();

                // Transparent thin-space breathing room OUTSIDE the colored Run so wrapping
                // can NEVER strand a grey background box at line start/end or drag preceding CJK chars!
                if (i > 0 && inlines[i - 1] != null)
                {
                    string prevTxt = inlines[i - 1].Text ?? "";
                    if (prevTxt.Length > 0)
                    {
                        char prevLast = prevTxt[prevTxt.Length - 1];
                        if (!char.IsWhiteSpace(prevLast)
                            && prevLast != '(' && prevLast != '（' && prevLast != '[' && prevLast != '【'
                            && prevLast != '「' && prevLast != '『' && prevLast != '/' && prevLast != '、')
                        {
                            tb.Inlines.Add(new Run("\u2009"));
                        }
                    }
                }

                var codeRun = new Run(codeVal)
                {
                    FontFamily = monoFont,
                    FontSize = Math.Max(11.0, fontSize - 1.0),
                    FontWeight = tok.Kind == AiMarkdownInlineKind.BoldCode ? FontWeights.SemiBold : FontWeights.Normal
                };
                codeRun.SetResourceReference(TextElement.BackgroundProperty, codeBgKey);
                codeRun.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                tb.Inlines.Add(codeRun);

                if (i + 1 < inlines.Count && inlines[i + 1] != null)
                {
                    string nextTxt = inlines[i + 1].Text ?? "";
                    if (nextTxt.Length > 0)
                    {
                        char nextFirst = nextTxt[0];
                        if (!char.IsWhiteSpace(nextFirst)
                            && nextFirst != ')' && nextFirst != '）' && nextFirst != ']' && nextFirst != '】'
                            && nextFirst != '」' && nextFirst != '』' && nextFirst != '/' && nextFirst != '、'
                            && nextFirst != '，' && nextFirst != '。' && nextFirst != '；' && nextFirst != '：'
                            && nextFirst != ',' && nextFirst != '.' && nextFirst != ';' && nextFirst != ':')
                        {
                            tb.Inlines.Add(new Run("\u2009"));
                        }
                    }
                }
            }
            else if (tok.Kind == AiMarkdownInlineKind.Link)
            {
                Uri parsedUri = null;
                string rawUrl = (tok.Url ?? "").Trim();
                bool isSafeHttp = rawUrl.Length > 0
                    && Uri.TryCreate(rawUrl, UriKind.Absolute, out parsedUri)
                    && parsedUri != null
                    && (string.Equals(parsedUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(parsedUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));

                if (isSafeHttp)
                {
                    string safeUrl = parsedUri.AbsoluteUri;
                    string labelText = string.IsNullOrEmpty(tok.Text) ? safeUrl : tok.Text;
                    var hl = new Hyperlink(new Run(labelText))
                    {
                        TextDecorations = TextDecorations.Underline,
                        FontWeight = FontWeights.Medium,
                        Cursor = Cursors.Hand,
                        ToolTip = safeUrl
                    };
                    hl.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
                    hl.Click += delegate { Launch(safeUrl); };
                    tb.Inlines.Add(hl);
                }
                else
                {
                    string labelText = string.IsNullOrEmpty(tok.Text) ? rawUrl : tok.Text;
                    var linkRun = new Run(labelText)
                    {
                        TextDecorations = TextDecorations.Underline,
                        FontWeight = FontWeights.Medium
                    };
                    if (rawUrl.Length > 0)
                        linkRun.ToolTip = rawUrl;
                    tb.Inlines.Add(linkRun);
                }
            }
            else
            {
                var run = new Run(tok.Text ?? "");
                if (tok.Kind == AiMarkdownInlineKind.Bold)
                {
                    run.FontWeight = FontWeights.SemiBold;
                }
                else if (tok.Kind == AiMarkdownInlineKind.Italic)
                {
                    run.FontStyle = FontStyles.Italic;
                }
                else if (tok.Kind == AiMarkdownInlineKind.BoldItalic)
                {
                    run.FontWeight = FontWeights.SemiBold;
                    run.FontStyle = FontStyles.Italic;
                }
                else if (tok.Kind == AiMarkdownInlineKind.Strikethrough)
                {
                    run.TextDecorations = TextDecorations.Strikethrough;
                    run.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
                }
                tb.Inlines.Add(run);
            }
        }
        return tb;
    }

    FrameworkElement BuildMarkdownCodeBlock(AiMarkdownBlock block, bool isFirst, bool isLast)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, isFirst ? 0 : 6, 0, isLast ? 0 : 10),
            SnapsToDevicePixels = true
        };
        card.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
        card.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
        RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);

        var bodyHost = new StackPanel();

        // Top bar: language tag + one-click Copy button inside tinted header strip (rounded corners via Border, no curved UIElement.Clip!)
        var hdrWrap = new Border
        {
            CornerRadius = new CornerRadius(9, 9, 0, 0),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(10, 4, 6, 4),
            SnapsToDevicePixels = true
        };
        hdrWrap.SetResourceReference(Border.BackgroundProperty, "ComposerBg");
        hdrWrap.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");
        RenderOptions.SetClearTypeHint(hdrWrap, ClearTypeHint.Enabled);

        var hdr = new Grid();
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var langTxt = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(block.Language) ? "代码" : block.Language.Trim(),
            FontFamily = UiTheme.ResolveMonoFontFamily(),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        langTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        Grid.SetColumn(langTxt, 0);
        hdr.Children.Add(langTxt);

        string codeText = block.Text ?? "";
        var copyBtn = new Button
        {
            Height = 22,
            Padding = new Thickness(6, 0, 7, 0),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = "复制代码块"
        };
        ApplyStyleIfFound(copyBtn, "GhostButtonCompact");
        var copyInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var copyIc = UiTheme.BuildStrokeIcon("IconGeoCopy", 10.5, "IconMutedBrush");
        copyIc.Margin = new Thickness(0, 0, 4, 0);
        copyInner.Children.Add(copyIc);
        var copyLbl = new TextBlock { Text = "复制", FontSize = 11 };
        copyLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        copyInner.Children.Add(copyLbl);
        copyBtn.Content = copyInner;
        copyBtn.Click += delegate
        {
            try
            {
                Clipboard.SetText(codeText);
                UiFeedback.ToastSuccess("代码已复制", win);
            }
            catch { }
        };
        Grid.SetColumn(copyBtn, 1);
        hdr.Children.Add(copyBtn);
        hdrWrap.Child = hdr;
        bodyHost.Children.Add(hdrWrap);

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(2, 0, 2, 1),
            Padding = new Thickness(10, 9, 10, 8)
        };
        RenderOptions.SetClearTypeHint(scroller, ClearTypeHint.Enabled);
        AttachHorizontalScrollWheelPassthrough(scroller);

        var codeBox = new TextBox
        {
            Text = codeText
        };
        ApplyStyleIfFound(codeBox, "MarkdownCodeTextBox");
        codeBox.Height = double.NaN;
        codeBox.MinHeight = 18;
        codeBox.IsReadOnly = true;
        codeBox.Background = Brushes.Transparent;
        codeBox.BorderThickness = new Thickness(0);
        codeBox.Padding = new Thickness(0);
        codeBox.TextWrapping = TextWrapping.NoWrap;
        codeBox.VerticalContentAlignment = VerticalAlignment.Top;
        codeBox.FontFamily = UiTheme.ResolveMonoFontFamily();
        codeBox.FontSize = 12;
        codeBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
        scroller.Content = codeBox;
        bodyHost.Children.Add(scroller);

        card.Child = bodyHost;
        return card;
    }

    FrameworkElement BuildMarkdownTable(AiMarkdownBlock block, bool isFirst, bool isLast, bool isStreaming)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, isFirst ? 0 : 6, 0, isLast ? 0 : 10),
            SnapsToDevicePixels = true
        };
        card.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
        card.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
        RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);

        if (block == null || block.TableRows == null || block.TableRows.Count == 0)
            return card;

        // Defensive cleanup: filter null rows and any stray separator-only rows
        List<string[]> rows = new List<string[]>(block.TableRows.Count);
        for (int r = 0; r < block.TableRows.Count; r++)
        {
            string[] candidate = block.TableRows[r];
            if (candidate == null || candidate.Length == 0) continue;
            if (IsSeparatorOnlyTableRow(candidate)) continue;
            rows.Add(candidate);
        }
        if (rows.Count == 0)
            return card;

        int colCount = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            if (rows[r].Length > colCount)
                colCount = rows[r].Length;
        }
        // Trim trailing completely-empty phantom columns across all rows
        while (colCount > 1)
        {
            bool lastColEmpty = true;
            for (int r = 0; r < rows.Count; r++)
            {
                if (colCount - 1 < rows[r].Length && !string.IsNullOrWhiteSpace(rows[r][colCount - 1]))
                {
                    lastColEmpty = false;
                    break;
                }
            }
            if (!lastColEmpty) break;
            colCount--;
        }
        if (colCount <= 0)
            return card;

        bool hasHeader = block.TableHasHeader;
        int bodyStart = hasHeader ? 1 : 0;
        bool hasBody = rows.Count > bodyStart;
        int bodyRowCount = hasBody ? (rows.Count - bodyStart) : 0;

        // Compute content-weighted comfortable minWidth & preferredWidth per column
        double[] minColW = new double[colCount];
        double[] prefColW = new double[colCount];
        double totalMinW = 0.0;
        double totalPrefW = 0.0;

        for (int c = 0; c < colCount; c++)
        {
            double headerUnits = 0.0;
            if (hasHeader && c < rows[0].Length)
                headerUnits = MeasureMarkdownDisplayUnits(rows[0][c]);

            List<double> bodyUnits = new List<double>();
            double maxBodyUnits = 0.0;
            for (int r = bodyStart; r < rows.Count; r++)
            {
                double u = c < rows[r].Length ? MeasureMarkdownDisplayUnits(rows[r][c]) : 0.0;
                bodyUnits.Add(u);
                if (u > maxBodyUnits) maxBodyUnits = u;
            }
            bodyUnits.Sort();
            double p80Units = bodyUnits.Count > 0
                ? bodyUnits[Math.Min(bodyUnits.Count - 1, (int)Math.Floor((bodyUnits.Count - 1) * 0.80))]
                : 0.0;

            double headerMin = hasHeader
                ? Math.Min(118.0, Math.Max(56.0, headerUnits * 7.2 + 24.0))
                : 54.0;

            double colMin;
            if (maxBodyUnits <= 5.5 && headerUnits <= 6.2)
            {
                // Compact index/status/unit column (floor 56 DIP so 2-3 char mono codes like N19/HX7 never wrap)
                double tightNeed = Math.Max(headerUnits, maxBodyUnits) * 7.4 + 24.0;
                colMin = Math.Max(56.0, Math.Min(80.0, tightNeed));
            }
            else
            {
                double bodyMin = Math.Min(122.0, p80Units * 6.5 + 24.0);
                colMin = Math.Max(58.0, Math.Min(130.0, Math.Max(headerMin, bodyMin)));
            }

            double contentUnits = Math.Max(headerUnits * 1.04, Math.Max(p80Units, Math.Min(maxBodyUnits, p80Units * 1.35)));
            double colPref = Math.Max(colMin, Math.Min(240.0, contentUnits * 7.0 + 24.0));

            minColW[c] = Math.Ceiling(colMin);
            prefColW[c] = Math.Ceiling(colPref);
            totalMinW += minColW[c];
            totalPrefW += prefColW[c];
        }

        // Non-clipping rounded container: preserves full ClearType subpixel rendering (zero curved UIElement.Clip!)
        bool hasFooter = !isStreaming || hasBody;
        var bodyHost = new Grid();
        bodyHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bodyHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tableHost = new Grid();
        Border headerBackdrop = null;
        if (hasHeader)
        {
            headerBackdrop = new Border
            {
                CornerRadius = (!hasBody && !hasFooter) ? new CornerRadius(9) : new CornerRadius(9, 9, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            headerBackdrop.SetResourceReference(Border.BackgroundProperty, "ComposerBg");
            tableHost.Children.Add(headerBackdrop);
        }

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0)
        };
        RenderOptions.SetClearTypeHint(scroller, ClearTypeHint.Enabled);
        AttachHorizontalScrollWheelPassthrough(scroller);

        var grid = new Grid { SnapsToDevicePixels = true };
        for (int r = 0; r < rows.Count; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Layer 1: Full-row hairlines & subtle alternating zebra rows painted beneath dividers & text
        Border headerRowTrack = null;
        if (hasHeader)
        {
            headerRowTrack = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, hasBody ? 1 : 0),
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            headerRowTrack.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            if (headerBackdrop != null)
            {
                Border capturedBackdrop = headerBackdrop;
                Border capturedHeaderRow = headerRowTrack;
                headerRowTrack.SizeChanged += delegate
                {
                    if (capturedHeaderRow.ActualHeight > 0.5)
                        capturedBackdrop.Height = capturedHeaderRow.ActualHeight;
                };
            }
            Grid.SetRow(headerRowTrack, 0);
            Grid.SetColumn(headerRowTrack, 0);
            Grid.SetColumnSpan(headerRowTrack, colCount);
            grid.Children.Add(headerRowTrack);
        }

        for (int r = bodyStart; r < rows.Count; r++)
        {
            if (((r - bodyStart) % 2) == 1)
            {
                var zebraBg = new Border
                {
                    Opacity = 0.28,
                    IsHitTestVisible = false
                };
                zebraBg.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                Grid.SetRow(zebraBg, r);
                Grid.SetColumn(zebraBg, 0);
                Grid.SetColumnSpan(zebraBg, colCount);
                grid.Children.Add(zebraBg);
            }
        }

        // Layer 2: Cell borders + aligned formatted content (ClipToBounds=true prevents cross-column text bleed)
        for (int r = 0; r < rows.Count; r++)
        {
            string[] rowCells = rows[r];
            bool isHeader = hasHeader && r == 0;

            for (int c = 0; c < colCount; c++)
            {
                string cellVal = c < rowCells.Length ? (rowCells[c] ?? "") : "";
                AiTableAlignment colAlign = (block.TableAlignments != null && c < block.TableAlignments.Count)
                    ? block.TableAlignments[c]
                    : AiTableAlignment.Left;
                TextAlignment textAlign = MapTableAlignment(colAlign);

                double topBorder = isHeader ? 0.0 : (r > bodyStart ? 1.0 : 0.0);
                double rightBorder = c < colCount - 1 ? 1.0 : 0.0;

                var cellBorder = new Border
                {
                    Background = Brushes.Transparent,
                    Padding = isHeader ? new Thickness(10, 7, 10, 7) : new Thickness(10, 6.5, 10, 6.5),
                    BorderThickness = new Thickness(0, topBorder, rightBorder, 0),
                    ClipToBounds = true,
                    SnapsToDevicePixels = true
                };
                cellBorder.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");

                var cellTb = BuildFormattedTextBlock(
                    cellVal,
                    isHeader ? 12.0 : 12.5,
                    isHeader ? FontWeights.SemiBold : FontWeights.Normal,
                    isHeader ? 18.5 : 19.5,
                    "TextPrimaryBrush",
                    textAlign,
                    isStreaming,
                    isHeader);
                cellTb.VerticalAlignment = isHeader ? VerticalAlignment.Center : VerticalAlignment.Top;
                cellBorder.Child = cellTb;

                Grid.SetRow(cellBorder, r);
                Grid.SetColumn(cellBorder, c);
                grid.Children.Add(cellBorder);
            }
        }

        scroller.Content = grid;
        tableHost.Children.Add(scroller);
        Grid.SetRow(tableHost, 0);
        bodyHost.Children.Add(tableHost);

        // Compact bottom utility bar (meta/scroll hint + one-click Copy Table) — keeps table TOP pure & uncluttered!
        TextBlock scrollHintTxt = null;
        string tsvCopy = SerializeTableToTsv(rows, colCount);
        string mdCopy = SerializeTableToMarkdown(rows, colCount, hasHeader, block.TableAlignments);

        if (hasFooter)
        {
            var footWrap = new Border
            {
                CornerRadius = new CornerRadius(0, 0, 9, 9),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 3, 6, 3),
                SnapsToDevicePixels = true
            };
            footWrap.SetResourceReference(Border.BackgroundProperty, "ComposerBg");
            footWrap.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");
            RenderOptions.SetClearTypeHint(footWrap, ClearTypeHint.Enabled);

            var footGrid = new Grid();
            footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string baseMeta = bodyRowCount > 0
                ? (bodyRowCount + " 行 × " + colCount + " 列")
                : (colCount + " 列");
            scrollHintTxt = new TextBlock
            {
                Text = baseMeta,
                Tag = baseMeta,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            scrollHintTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetColumn(scrollHintTxt, 0);
            footGrid.Children.Add(scrollHintTxt);

            if (!isStreaming)
            {
                var copyTblBtn = new Button
                {
                    Height = 20,
                    Padding = new Thickness(6, 0, 7, 0),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    ToolTip = "复制表格内容（制表符分隔，可直接粘贴到 Excel/WPS；右键表格可复制 Markdown）"
                };
                ApplyStyleIfFound(copyTblBtn, "GhostButtonCompact");
                var btnInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var btnIc = UiTheme.BuildStrokeIcon("IconGeoCopy", 10, "IconMutedBrush");
                btnIc.Margin = new Thickness(0, 0, 4, 0);
                btnInner.Children.Add(btnIc);
                var btnLbl = new TextBlock { Text = "复制表格", FontSize = 10.5 };
                btnLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                btnInner.Children.Add(btnLbl);
                copyTblBtn.Content = btnInner;
                copyTblBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(tsvCopy);
                        UiFeedback.ToastSuccess("表格已复制（可直接粘贴到 Excel）", win);
                    }
                    catch { }
                };
                Grid.SetColumn(copyTblBtn, 1);
                footGrid.Children.Add(copyTblBtn);
            }

            footWrap.Child = footGrid;
            Grid.SetRow(footWrap, 1);
            bodyHost.Children.Add(footWrap);
        }

        // Right-click context menu on table card for TSV & Markdown copy
        var tblMenu = new ContextMenu();
        var copyTsvItem = new MenuItem
        {
            Header = "复制表格（可直接粘贴到 Excel）",
            Icon = UiTheme.BuildStrokeIcon("IconGeoCopy", 13, "IconDefaultBrush")
        };
        copyTsvItem.Click += delegate
        {
            try
            {
                Clipboard.SetText(tsvCopy);
                UiFeedback.ToastSuccess("表格已复制（可直接粘贴到 Excel）", win);
            }
            catch { }
        };
        var copyMdItem = new MenuItem
        {
            Header = "复制为 Markdown 表格",
            Icon = UiTheme.BuildStrokeIcon("IconGeoDocument", 13, "IconDefaultBrush")
        };
        copyMdItem.Click += delegate
        {
            try
            {
                Clipboard.SetText(mdCopy);
                UiFeedback.ToastSuccess("Markdown 表格已复制", win);
            }
            catch { }
        };
        tblMenu.Items.Add(copyTsvItem);
        tblMenu.Items.Add(copyMdItem);
        card.ContextMenu = tblMenu;

        card.Child = bodyHost;

        var tableState = new ResponsiveMarkdownTableState
        {
            TableCardRef = new WeakReference(card),
            ScrollerRef = new WeakReference(scroller),
            GridRef = new WeakReference(grid),
            ScrollHintRef = scrollHintTxt != null ? new WeakReference(scrollHintTxt) : null,
            MinColWidths = minColW,
            PreferredColWidths = prefColW,
            TotalMinWidth = totalMinW,
            TotalPreferredWidth = totalPrefW,
            ColCount = colCount,
            LastScrollMode = null,
            LastAppliedWidth = 0.0
        };
        ApplyTableResponsiveLayout(tableState, GetMarkdownAvailableWidth(), true);
        RegisterResponsiveMarkdownTable(tableState);
        Border loadedBackdrop = headerBackdrop;
        Border loadedHeaderRow = headerRowTrack;
        card.Loaded += delegate
        {
            ApplyTableResponsiveLayout(tableState, GetMarkdownAvailableWidth(), false);
            if (loadedBackdrop != null && loadedHeaderRow != null && loadedHeaderRow.ActualHeight > 0.5)
                loadedBackdrop.Height = loadedHeaderRow.ActualHeight;
        };

        return card;
    }

    FrameworkElement BuildToolTraceRow(AiChatEntry entry)
    {
        var txt = new TextBlock
        {
            Text = (entry.Text ?? "").Replace("\r", " ").Replace("\n", " "),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 6, 3)
        };
        txt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        return txt;
    }

    /// <summary>
    /// Inline Proof Pairing Confirmation strictly matching 02-AI对话.png:
    /// - Left-aligned directly on canvas (no outer box)
    /// - Title "请核对新旧顺序"
    /// - Two rows with file icon: "旧版  <file>" / "新版  <file>"
    /// - Swap icon button on right (actually swaps oldFile, newFile, and labels!)
    /// - Condition summary line
    /// - Prominent white pill CTA "开始校验" + subtle "取消"
    /// </summary>
    FrameworkElement BuildProofPairingCard(AiChatEntry entry)
    {
        AiPendingConfirmation conf = entry.Confirmation;
        var root = new StackPanel
        {
            Name = "ProofPairingSlot",
            Margin = new Thickness(0, 8, 4, 12)
        };

        if (conf == null)
            return root;

        if (conf.Status == AiConfirmationStatus.Cancelled)
        {
            var cancelledTxt = new TextBlock
            {
                Text = "已取消本次包装校验",
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            };
            cancelledTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            root.Children.Add(cancelledTxt);
            return root;
        }

        var heading = new TextBlock
        {
            Text = "请核对新旧顺序",
            FontSize = 14,
            FontWeight = FontWeights.Normal,
            Margin = new Thickness(0, 0, 0, 12)
        };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        root.Children.Add(heading);

        // Two file rows on left + Swap button on right
        var pairGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        pairGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pairGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var filesStack = new StackPanel();
        string oldName = string.IsNullOrEmpty(conf.ProofOldFile) ? "未选择" : System.IO.Path.GetFileName(conf.ProofOldFile);
        string newName = string.IsNullOrEmpty(conf.ProofNewFile) ? "未选择" : System.IO.Path.GetFileName(conf.ProofNewFile);

        filesStack.Children.Add(BuildProofPairFileRow("ProofOldFileRow", "旧版", oldName, conf.ProofOldFile));
        var newRow = BuildProofPairFileRow("ProofNewFileRow", "新版", newName, conf.ProofNewFile);
        newRow.Margin = new Thickness(0, 10, 0, 0);
        filesStack.Children.Add(newRow);

        Grid.SetColumn(filesStack, 0);
        pairGrid.Children.Add(filesStack);

        string confId = conf.Id;
        if (conf.Status == AiConfirmationStatus.Pending)
        {
            var swapBtn = new Button
            {
                Name = "ProofSwapBtn",
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null
            };
            ApplyStyleIfFound(swapBtn, "IconButton");
            UiTheme.ConfigureIconButton(swapBtn, "IconGeoSwap", 16, "交换新旧文件顺序", null, "IconDefaultBrush");
            swapBtn.Click += delegate
            {
                if (aiOrchestrator != null)
                    aiOrchestrator.SwapProofPairingFiles(confId);
            };
            Grid.SetColumn(swapBtn, 1);
            pairGrid.Children.Add(swapBtn);
        }

        root.Children.Add(pairGrid);

        // Condition summary row
        if (!string.IsNullOrWhiteSpace(conf.ProofConditionSummary))
        {
            var condTxt = new TextBlock
            {
                Text = conf.ProofConditionSummary,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, conf.ExtraFiles != null && conf.ExtraFiles.Count > 2 ? 8 : 14)
            };
            condTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            root.Children.Add(condTxt);
        }

        // If user originally attached >2 files, keep extra files accessible to adjust selection before confirming!
        if (conf.Status == AiConfirmationStatus.Pending && conf.ExtraFiles != null && conf.ExtraFiles.Count > 2)
        {
            var switchBtn = new Button
            {
                Content = "从已附带的 " + conf.ExtraFiles.Count + " 份文件中重选新旧稿",
                HorizontalAlignment = HorizontalAlignment.Left,
                Height = 26,
                Padding = new Thickness(0, 0, 6, 0),
                Margin = new Thickness(0, 0, 0, 10),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(switchBtn, "GhostButtonCompact");
            List<string> retained = new List<string>(conf.ExtraFiles);
            string capturedMode = conf.ProofMode;
            bool capturedAlign = conf.ProofAutoAlign;
            bool capturedOcr = conf.ProofUseOcr;
            switchBtn.Click += delegate
            {
                if (aiOrchestrator != null)
                    aiOrchestrator.CancelConfirmation(confId);
                ShowFileDisambiguationInChat(retained, true, capturedMode, capturedAlign, capturedOcr);
            };
            root.Children.Add(switchBtn);
        }

        // Prominent white pill CTA "开始校验" + subtle cancel
        if (conf.Status == AiConfirmationStatus.Pending)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var startBtn = new Button
            {
                Name = "ProofStartConfirmBtn",
                Content = "开始校验",
                MinWidth = 104,
                Height = 36,
                Padding = new Thickness(20, 0, 20, 0),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(startBtn, "PrimaryButton");
            AutomationProperties.SetName(startBtn, "开始校验");
            startBtn.Click += async delegate
            {
                await ApproveConfirmationFromUiAsync(confId);
            };
            actions.Children.Add(startBtn);

            var cancelBtn = new Button
            {
                Name = "ProofCancelConfirmBtn",
                Content = "取消",
                Height = 36,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(cancelBtn, "GhostButton");
            AutomationProperties.SetName(cancelBtn, "取消校验");
            cancelBtn.Click += delegate
            {
                if (aiOrchestrator != null)
                    aiOrchestrator.CancelConfirmation(confId);
            };
            actions.Children.Add(cancelBtn);

            root.Children.Add(actions);
        }

        return root;
    }

    Grid BuildProofPairFileRow(string name, string roleLabel, string fileName, string fullPath)
    {
        var g = new Grid
        {
            Name = name,
            ToolTip = string.IsNullOrEmpty(fullPath) ? fileName : fullPath
        };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = UiTheme.BuildStrokeIcon("IconGeoDocument", 15, "IconDefaultBrush");
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var role = new TextBlock
        {
            Text = roleLabel,
            FontSize = 13,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        role.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(role, 1);
        g.Children.Add(role);

        var fileTxt = new TextBlock
        {
            Text = AiAttachment.FormatMiddleEllipsis(fileName, 22),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        fileTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(fileTxt, 2);
        g.Children.Add(fileTxt);

        return g;
    }

    FrameworkElement BuildChoiceCard(AiChatEntry entry)
    {
        AiChoicePayload choice = entry.Choice;
        var root = new StackPanel { Margin = new Thickness(0, 8, 4, 12) };
        if (choice == null) return root;

        var title = new TextBlock
        {
            Text = string.IsNullOrEmpty(choice.Title) ? "请选择处理方式" : choice.Title,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 6)
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        root.Children.Add(title);

        if (choice.Resolved)
        {
            var doneTxt = new TextBlock
            {
                Text = string.IsNullOrEmpty(choice.ResolvedSummary) ? "已选择处理方式" : choice.ResolvedSummary,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap
            };
            doneTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            root.Children.Add(doneTxt);
            return root;
        }

        if (!string.IsNullOrWhiteSpace(choice.Summary))
        {
            var sub = new TextBlock
            {
                Text = choice.Summary,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            root.Children.Add(sub);
        }

        List<AiAttachment> allFiles = choice.Files ?? new List<AiAttachment>();
        List<AiAttachment> pdfFiles = allFiles.Where(delegate(AiAttachment a)
        {
            return a != null && !a.IsDirectory && (a.Extension == ".pdf" || a.Extension == ".ai");
        }).ToList();

        string entryId = entry.Id;

        // If >2 PDF/AI files: explicit old/new selector retaining ALL extra files!
        if (pdfFiles.Count > 2)
        {
            var selectorBox = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

            var oldCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 6) };
            var newCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 0; i < pdfFiles.Count; i++)
            {
                string label = AiAttachment.FormatMiddleEllipsis(pdfFiles[i].DisplayName, 24);
                oldCombo.Items.Add(new ComboBoxItem { Content = "旧版：" + label, Tag = pdfFiles[i].Path, ToolTip = pdfFiles[i].Path });
                newCombo.Items.Add(new ComboBoxItem { Content = "新版：" + label, Tag = pdfFiles[i].Path, ToolTip = pdfFiles[i].Path });
            }
            oldCombo.SelectedIndex = 0;
            newCombo.SelectedIndex = 1;
            selectorBox.Children.Add(oldCombo);
            selectorBox.Children.Add(newCombo);

            var pairBtn = new Button
            {
                Content = "核对所选两版包装",
                Height = 36,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(16, 0, 16, 0),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(pairBtn, "PrimaryButton");
            pairBtn.Click += delegate
            {
                var oldItem = oldCombo.SelectedItem as ComboBoxItem;
                var newItem = newCombo.SelectedItem as ComboBoxItem;
                string pOld = oldItem != null ? (oldItem.Tag as string) : null;
                string pNew = newItem != null ? (newItem.Tag as string) : null;
                if (string.IsNullOrEmpty(pOld) || string.IsNullOrEmpty(pNew)) return;
                if (string.Equals(pOld, pNew, StringComparison.OrdinalIgnoreCase))
                {
                    UiFeedback.ToastWarning("旧版和新版不能选择同一份文件", win);
                    return;
                }
                List<string> allPaths = pdfFiles.Select(delegate(AiAttachment a) { return a.Path; }).ToList();
                if (aiOrchestrator != null)
                {
                    aiOrchestrator.MarkChoiceResolved(entryId, "已选择旧版与新版进行顺序核对");
                    aiOrchestrator.EnqueueProofPairingConfirmation(pOld, pNew, choice.ProofMode, choice.ProofAutoAlign, choice.ProofUseOcr, allPaths, AiEngineSource.Offline);
                }
            };
            selectorBox.Children.Add(pairBtn);
            root.Children.Add(selectorBox);
        }

        var btnWrap = new WrapPanel();

        // 2 PDF/AI files -> jump directly to inline Proof Pairing confirmation (still stays narrow!)
        if (pdfFiles.Count == 2)
        {
            var proofBtn = new Button
            {
                Content = "对比这两版包装",
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(proofBtn, "PrimaryButtonRegular");
            proofBtn.Click += delegate
            {
                if (aiOrchestrator != null)
                {
                    aiOrchestrator.MarkChoiceResolved(entryId, "已进入新旧顺序核对");
                    aiOrchestrator.EnqueueProofPairingConfirmation(pdfFiles[0].Path, pdfFiles[1].Path, choice.ProofMode, choice.ProofAutoAlign, choice.ProofUseOcr, null, AiEngineSource.Offline);
                }
            };
            btnWrap.Children.Add(proofBtn);
        }
        else if (pdfFiles.Count == 1)
        {
            var proofOneBtn = new Button
            {
                Content = "包装校验（补充另一版）",
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(proofOneBtn, "SecondaryButton");
            proofOneBtn.Click += delegate
            {
                pendingProofFirstFile = pdfFiles[0].Path;
                pendingProofMode = choice.ProofMode ?? "standard";
                pendingProofAutoAlign = choice.ProofAutoAlign;
                pendingProofUseOcr = choice.ProofUseOcr;
                if (aiOrchestrator != null)
                {
                    aiOrchestrator.MarkChoiceResolved(entryId, "已保留为第一版文件");
                    aiOrchestrator.AddAssistantEntry("已保留「" + pdfFiles[0].DisplayName + "」，请再添加另一版文件。", AiEngineSource.Offline, false, false);
                }
            };
            btnWrap.Children.Add(proofOneBtn);
        }

        // Art extraction option if any PDF or folder
        List<string> artPaths = allFiles.Where(delegate(AiAttachment a)
        {
            return a != null && (a.IsDirectory || a.Extension == ".pdf");
        }).Select(delegate(AiAttachment a) { return a.Path; }).ToList();

        if (artPaths.Count > 0)
        {
            var artBtn = new Button
            {
                Content = artPaths.Count > 1 ? ("导入文版提取（" + artPaths.Count + " 份）") : "导入文版提取",
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(artBtn, pdfFiles.Count == 1 ? "PrimaryButtonRegular" : "SecondaryButton");
            artBtn.Click += delegate
            {
                if (aiOrchestrator != null)
                    aiOrchestrator.MarkChoiceResolved(entryId, "已导入文版提取");
                ToolPrefillPayload prefill = new ToolPrefillPayload
                {
                    PluginKey = "art",
                    AttachedFiles = artPaths.ToArray(),
                    OpenNewTask = true,
                    AutoRunWhenValid = false
                };
                CreateNewTask("art", prefill);
            };
            btnWrap.Children.Add(artBtn);
        }

        var inspectBtn = new Button
        {
            Content = "查看文件信息",
            Margin = new Thickness(0, 0, 8, 6),
            Cursor = Cursors.Hand
        };
        ApplyStyleIfFound(inspectBtn, "GhostButton");
        inspectBtn.Click += async delegate
        {
            List<string> paths = allFiles.Select(delegate(AiAttachment a) { return a.Path; }).ToList();
            if (aiOrchestrator != null)
                aiOrchestrator.MarkChoiceResolved(entryId, "正在检查文件信息");
            await RunOrchestratorTurnAsync("查看文件信息", paths);
        };
        btnWrap.Children.Add(inspectBtn);

        root.Children.Add(btnWrap);
        return root;
    }

    FrameworkElement BuildConfirmationCard(AiChatEntry entry)
    {
        AiPendingConfirmation conf = entry.Confirmation;
        var root = new StackPanel { Margin = new Thickness(0, 8, 4, 12) };
        if (conf == null) return root;

        if (conf.Status == AiConfirmationStatus.Cancelled)
        {
            var cancelledTxt = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.Text) ? "已取消操作" : entry.Text,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            };
            cancelledTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            root.Children.Add(cancelledTxt);
            return root;
        }

        var title = new TextBlock
        {
            Text = conf.Spec != null && !string.IsNullOrWhiteSpace(conf.Spec.Title) ? conf.Spec.Title : "确认执行操作",
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 6)
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        root.Children.Add(title);

        string summary = conf.Spec != null ? conf.Spec.Summary : entry.Text;
        if (!string.IsNullOrWhiteSpace(summary))
        {
            var s = new TextBlock
            {
                Text = summary,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            s.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            root.Children.Add(s);
        }

        if (conf.Spec != null && conf.Spec.Details != null && conf.Spec.Details.Count > 0)
        {
            var box = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 12)
            };
            box.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
            box.SetResourceReference(Border.BorderBrushProperty, "PanelBorderBrush");
            RenderOptions.SetClearTypeHint(box, ClearTypeHint.Enabled);
            var kvStack = new StackPanel();
            foreach (KeyValuePair<string, string> kv in conf.Spec.Details)
            {
                var r = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var kText = new TextBlock { Text = kv.Key, FontSize = 12 };
                kText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                var vText = new TextBlock { Text = kv.Value, FontSize = 12, TextWrapping = TextWrapping.Wrap };
                vText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                Grid.SetColumn(vText, 1);
                r.Children.Add(kText);
                r.Children.Add(vText);
                kvStack.Children.Add(r);
            }
            box.Child = kvStack;
            root.Children.Add(box);
        }

        if (conf.Status == AiConfirmationStatus.Pending)
        {
            string confId = conf.Id;
            var actions = new StackPanel { Orientation = Orientation.Horizontal };

            var okBtn = new Button
            {
                Content = conf.Spec != null && !string.IsNullOrWhiteSpace(conf.Spec.ConfirmLabel) ? conf.Spec.ConfirmLabel : "确认执行",
                Height = 36,
                Padding = new Thickness(18, 0, 18, 0),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(okBtn, "PrimaryButton");
            okBtn.Click += async delegate { await ApproveConfirmationFromUiAsync(confId); };
            actions.Children.Add(okBtn);

            var cancelBtn = new Button
            {
                Content = conf.Spec != null && !string.IsNullOrWhiteSpace(conf.Spec.CancelLabel) ? conf.Spec.CancelLabel : "取消",
                Height = 36,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            ApplyStyleIfFound(cancelBtn, "GhostButton");
            cancelBtn.Click += delegate
            {
                if (aiOrchestrator != null) aiOrchestrator.CancelConfirmation(confId);
            };
            actions.Children.Add(cancelBtn);
            root.Children.Add(actions);
        }

        return root;
    }

    FrameworkElement BuildProgressCard(AiChatEntry entry)
    {
        // Lightweight single-step timeline row matching the unified vertical execution trace
        bool hasArgs = !string.IsNullOrWhiteSpace(entry.ToolArgsSummary);
        var rowGrid = new Grid
        {
            Margin = new Thickness(0, 4, 4, 6),
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var railCol = new Grid
        {
            Width = 19,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (hasArgs)
        {
            var rail = new System.Windows.Shapes.Rectangle
            {
                Width = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0, 14, 0, 4),
                SnapsToDevicePixels = true
            };
            rail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineRailBrush");
            railCol.Children.Add(rail);
        }
        FrameworkElement node = BuildTimelineStatusNode(entry.IsBusy ? TimelineNodeKind.Running : TimelineNodeKind.Success, 6.0);
        Panel.SetZIndex(node, 2);
        railCol.Children.Add(node);
        Grid.SetColumn(railCol, 0);
        rowGrid.Children.Add(railCol);

        var infoStack = new StackPanel
        {
            Margin = new Thickness(7, 2, 0, 2)
        };
        string stepTitle = !string.IsNullOrWhiteSpace(entry.ProgressText)
            ? entry.ProgressText
            : (!string.IsNullOrWhiteSpace(entry.ToolName) ? ("正在" + AiOrchestrator.GetToolDisplayLabel(entry.ToolName) + "…") : (entry.Text ?? "正在执行…"));
        var text = new TextBlock
        {
            Text = stepTitle,
            FontSize = 12.5,
            FontWeight = entry.IsBusy ? FontWeights.Medium : FontWeights.Normal,
            MinHeight = 23,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        infoStack.Children.Add(text);

        if (hasArgs)
        {
            var argTxt = new TextBlock
            {
                Text = entry.ToolArgsSummary,
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            argTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            infoStack.Children.Add(argTxt);
        }

        Grid.SetColumn(infoStack, 1);
        rowGrid.Children.Add(infoStack);
        return rowGrid;
    }

    FrameworkElement BuildResultCard(AiChatEntry entry)
    {
        AiToolResult res = entry.Result;
        bool ok = res == null || res.Success;
        string entryId = entry.Id ?? "";
        string msg = res != null && !string.IsNullOrEmpty(res.Message) ? res.Message : (entry.Text ?? "");
        string stepLabel = !string.IsNullOrWhiteSpace(entry.ToolName)
            ? AiOrchestrator.GetToolDisplayLabel(entry.ToolName)
            : (ok ? "操作已完成" : "操作失败");
        string durText = FormatTimelineDuration(entry.DurationMs, 50);

        bool isOnlineToolStep = entry.SourceEngine == AiEngineSource.Online && !string.IsNullOrWhiteSpace(entry.ToolName);
        bool hasDetails = !string.IsNullOrWhiteSpace(entry.ToolArgsSummary) || !string.IsNullOrWhiteSpace(msg);
        bool showDetails = !isOnlineToolStep || expandedStepDetailIds.Contains(entryId) || !ok;

        List<string> validThumbs = new List<string>();
        if (res != null && res.PreviewPaths != null && res.PreviewPaths.Count > 0)
        {
            int limit = Math.Min(3, res.PreviewPaths.Count);
            for (int i = 0; i < limit; i++)
            {
                string p = res.PreviewPaths[i];
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                    validThumbs.Add(p);
            }
        }

        string targetTaskId = !string.IsNullOrEmpty(entry.TargetTaskId)
            ? entry.TargetTaskId
            : (res != null ? res.TargetTaskId : "");
        string navKey = res != null ? res.NavigateKey : "";
        bool canFocusTask = (!string.IsNullOrEmpty(targetTaskId) && IsTaskOpen(targetTaskId))
            || (!string.IsNullOrEmpty(navKey) && !string.Equals(navKey, "home", StringComparison.OrdinalIgnoreCase));
        bool hasOutFolder = res != null && !string.IsNullOrEmpty(res.OutputFolder) && Directory.Exists(res.OutputFolder);
        bool hasReportPath = res != null && !string.IsNullOrEmpty(res.ReportPath) && File.Exists(res.ReportPath);
        bool hasActions = canFocusTask || hasOutFolder || hasReportPath;
        bool hasPersistentSub = validThumbs.Count > 0 || hasActions;

        var rowGrid = new Grid
        {
            Margin = new Thickness(0, 4, 4, 8),
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(19) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var railCol = new Grid
        {
            Width = 19,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var lowerRail = new System.Windows.Shapes.Rectangle
        {
            Width = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 14, 0, 6),
            SnapsToDevicePixels = true,
            Visibility = (hasPersistentSub || (hasDetails && showDetails)) ? Visibility.Visible : Visibility.Collapsed
        };
        lowerRail.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TimelineRailBrush");
        railCol.Children.Add(lowerRail);

        FrameworkElement statusNode = BuildTimelineStatusNode(ok ? TimelineNodeKind.Success : TimelineNodeKind.Error, 6.0);
        Panel.SetZIndex(statusNode, 2);
        railCol.Children.Add(statusNode);
        Grid.SetColumn(railCol, 0);
        rowGrid.Children.Add(railCol);

        var stack = new StackPanel
        {
            Margin = new Thickness(7, 0, 0, 2)
        };

        var hdrBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Margin = new Thickness(-5, 2, 0, 0),
            Padding = new Thickness(5, 0, 0, 0),
            Height = 23
        };
        hdrBorder.MouseEnter += delegate { hdrBorder.SetResourceReference(Border.BackgroundProperty, "TimelineRowHoverBg"); };
        hdrBorder.MouseLeave += delegate { hdrBorder.Background = Brushes.Transparent; };

        var hdrGrid = new Grid();
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleCluster = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleCluster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleCluster.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hdrTitle = new TextBlock
        {
            Text = stepLabel,
            FontSize = 12.5,
            FontWeight = FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = stepLabel
        };
        hdrTitle.SetResourceReference(TextBlock.ForegroundProperty, ok ? "TextPrimaryBrush" : "DangerBrush");
        Grid.SetColumn(hdrTitle, 0);
        titleCluster.Children.Add(hdrTitle);

        if (!string.IsNullOrEmpty(durText))
        {
            var durTxt = new TextBlock
            {
                Text = durText,
                FontSize = 10.5,
                Margin = new Thickness(6, 0.5, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.75
            };
            durTxt.SetResourceReference(TextBlock.FontFamilyProperty, "UiMonoFontFamily");
            durTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            Grid.SetColumn(durTxt, 1);
            titleCluster.Children.Add(durTxt);
        }

        Grid.SetColumn(titleCluster, 0);
        hdrGrid.Children.Add(titleCluster);

        Border detailCard = null;
        if (hasDetails)
        {
            detailCard = BuildTimelineDetailCard(entry.ToolArgsSummary, msg, showDetails);

            var toggleBtn = new Button
            {
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                Content = showDetails ? "收起" : "详情"
            };
            ApplyStyleIfFound(toggleBtn, "TimelineMicroButton");
            if (toggleBtn.Style == null)
                ApplyStyleIfFound(toggleBtn, "GhostButtonCompact");

            Border capturedDetail = detailCard;
            toggleBtn.Click += delegate
            {
                bool next = capturedDetail.Visibility != Visibility.Visible;
                capturedDetail.Visibility = next ? Visibility.Visible : Visibility.Collapsed;
                toggleBtn.Content = next ? "收起" : "详情";
                lowerRail.Visibility = (hasPersistentSub || next) ? Visibility.Visible : Visibility.Collapsed;
                if (next)
                {
                    expandedStepDetailIds.Add(entryId);
                    AnimateTimelineReveal(capturedDetail);
                }
                else
                {
                    expandedStepDetailIds.Remove(entryId);
                }
            };
            Grid.SetColumn(toggleBtn, 1);
            hdrGrid.Children.Add(toggleBtn);
        }

        hdrBorder.Child = hdrGrid;
        stack.Children.Add(hdrBorder);

        if (detailCard != null)
        {
            stack.Children.Add(detailCard);
        }

        List<Button> resultActions = new List<Button>();
        if (hasActions)
        {
            bool compactLabel = validThumbs.Count == 1;
            if (canFocusTask)
            {
                string capturedTaskId = targetTaskId;
                string capturedNavKey = navKey;
                resultActions.Add(MakeTimelineActionLink("IconGeoExternal", compactLabel ? "查看" : "查看任务", delegate
                {
                    if (!string.IsNullOrEmpty(capturedTaskId) && IsTaskOpen(capturedTaskId))
                        ActivateTaskById(capturedTaskId);
                    else if (!string.IsNullOrEmpty(capturedNavKey))
                        OpenOrFocusTool(capturedNavKey);
                }));
            }
            if (hasOutFolder)
            {
                string outDir = res.OutputFolder;
                resultActions.Add(MakeTimelineActionLink("IconGeoFolder", compactLabel ? "目录" : "打开目录", delegate { Launch(outDir); }));
            }
            if (hasReportPath)
            {
                string rpt = res.ReportPath;
                resultActions.Add(MakeTimelineActionLink("IconGeoDocument", compactLabel ? "报告" : "查看报告", delegate { Launch(rpt); }));
            }
        }

        bool actionsEmbedded = false;
        if (validThumbs.Count == 1)
        {
            FrameworkElement mediaCard = BuildTimelineMediaArtifactCard(validThumbs[0], stepLabel, resultActions);
            if (mediaCard != null)
            {
                mediaCard.Margin = new Thickness(0, 5, 5, 2);
                stack.Children.Add(mediaCard);
                actionsEmbedded = true;
            }
        }
        else if (validThumbs.Count > 1)
        {
            var thumbs = new StackPanel { Margin = new Thickness(0, 5, 5, 2) };
            for (int i = 0; i < validThumbs.Count; i++)
            {
                FrameworkElement mediaCard = BuildTimelineMediaArtifactCard(validThumbs[i], stepLabel, null);
                if (mediaCard == null) continue;
                mediaCard.Margin = new Thickness(0, 0, 0, 4);
                thumbs.Children.Add(mediaCard);
            }
            if (thumbs.Children.Count > 0) stack.Children.Add(thumbs);
        }

        if (!actionsEmbedded && resultActions.Count > 0)
        {
            var actions = new WrapPanel { Margin = new Thickness(-5, 2, 0, 0) };
            for (int i = 0; i < resultActions.Count; i++)
                actions.Children.Add(resultActions[i]);
            stack.Children.Add(actions);
        }

        Grid.SetColumn(stack, 1);
        rowGrid.Children.Add(stack);
        return rowGrid;
    }

    FrameworkElement BuildErrorCard(AiChatEntry entry)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 4, 10) };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        string iconKey = entry.IsStopped ? "IconGeoInfo" : "IconGeoAlert";
        string brushKey = entry.IsStopped ? "TextSecondaryBrush" : "DangerBrush";
        var ic = UiTheme.BuildStrokeIcon(iconKey, 15, brushKey);
        ic.Margin = new Thickness(0, 2, 7, 0);
        ic.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(ic, 0);
        row.Children.Add(ic);

        var txt = new TextBlock
        {
            Text = entry.Text ?? (entry.IsStopped ? "已停止当前任务。" : "操作遇到错误"),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20
        };
        txt.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        Grid.SetColumn(txt, 1);
        row.Children.Add(txt);
        stack.Children.Add(row);

        if (entry.IsRetryable || entry.ShowSettingsAction)
        {
            var actions = new WrapPanel { Margin = new Thickness(22, 8, 0, 0) };
            if (entry.IsRetryable)
            {
                string retryPrompt = entry.RetryPrompt;
                List<string> retryFiles = entry.RetryAttachments != null
                    ? new List<string>(entry.RetryAttachments)
                    : new List<string>();
                actions.Children.Add(MakeCompactResultAction("重试", async delegate
                {
                    await SubmitHomeAiPromptAsync(retryPrompt, retryFiles);
                }));
            }
            if (entry.ShowSettingsAction)
            {
                var setBtn = new Button
                {
                    Content = "AI 设置",
                    Margin = new Thickness(0, 0, 6, 4),
                    FontSize = 12,
                    Cursor = Cursors.Hand
                };
                ApplyStyleIfFound(setBtn, "GhostButtonCompact");
                setBtn.Click += delegate { OpenSettings("ai", null); };
                actions.Children.Add(setBtn);
            }
            stack.Children.Add(actions);
        }

        return stack;
    }

    Button MakeCompactResultAction(string label, Action onClick)
    {
        var btn = new Button
        {
            Content = label,
            Margin = new Thickness(0, 0, 6, 4),
            FontSize = 12,
            Cursor = Cursors.Hand
        };
        ApplyStyleIfFound(btn, "SecondaryButtonCompact");
        btn.Click += delegate { if (onClick != null) onClick(); };
        return btn;
    }

    static BitmapSource LoadThumbnailSafe(string path, int decodeWidth)
    {
        try
        {
            using (var fs = File.OpenRead(path))
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = decodeWidth;
                img.StreamSource = fs;
                img.EndInit();
                img.Freeze();
                return img;
            }
        }
        catch { return null; }
    }

    static void ApplyStyleIfFound(FrameworkElement el, string styleKey)
    {
        if (el == null || string.IsNullOrEmpty(styleKey)) return;
        Style st = UiTheme.StyleOf(styleKey);
        if (st != null) el.Style = st;
    }

    // ==================== Public UI Audit Hook (matches 02-AI对话.png in Compact mode!) ====================

    public void InjectAuditChatPreview()
    {
        WireOrchestratorOnce();
        ClearPendingProofFollowUp();
        CloseAiPopovers(false);

        string sampleDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例");
        string oldSample = System.IO.Path.Combine(sampleDir, "旧版.pdf");
        string newSample = System.IO.Path.Combine(sampleDir, "新版.pdf");

        if (aiOrchestrator != null)
        {
            aiOrchestrator.ResetConversation();
            aiOrchestrator.AddUserEntry("帮我对比这两版包装", null, AiEngineSource.Offline);
            aiOrchestrator.EnqueueProofPairingConfirmation(oldSample, newSample, "standard", true, false, null, AiEngineSource.Offline);
        }
        else
        {
            lastRenderedEntries.Clear();
            entryWidgets.Clear();
            if (chatMessagesPanel != null) chatMessagesPanel.Children.Clear();
            UpsertChatEntry(new AiChatEntry
            {
                Id = "audit-u1",
                Role = ChatMessageRole.User,
                Text = "帮我对比这两版包装",
                SourceEngine = AiEngineSource.Offline
            });
            UpsertChatEntry(new AiChatEntry
            {
                Id = "audit-p1",
                Role = ChatMessageRole.Assistant,
                CardKind = AiCardKind.Confirmation,
                ToolName = "proof_run_compare",
                ConfirmationId = "audit-proof-pair-1",
                Confirmation = new AiPendingConfirmation
                {
                    Id = "audit-proof-pair-1",
                    ToolName = "proof_run_compare",
                    TargetPluginKey = "proof",
                    Status = AiConfirmationStatus.Pending,
                    IsProofPairing = true,
                    RequiresExplicitConfirmation = true,
                    ProofOldFile = oldSample,
                    ProofNewFile = newSample,
                    ProofMode = "standard",
                    ProofAutoAlign = true,
                    ProofUseOcr = false,
                    ProofConditionSummary = "标准模式 · 自动对齐开 · OCR 关"
                },
                Text = "请核对新旧顺序",
                SourceEngine = AiEngineSource.Offline
            });
        }

        SelectPage("home");
    }
}
