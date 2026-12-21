using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Toolbox.Core
{
    public enum SplitLayoutMode
    {
        Single = 0,
        Horizontal = 1,
        Vertical = 2
    }

    public sealed class WorkspaceLayoutSnapshot
    {
        public SplitLayoutMode Mode { get; set; }
        public double SplitRatio { get; set; }
        public string Pane0TabId { get; set; }
        public string Pane1TabId { get; set; }
        public int ActivePaneIndex { get; set; }
        public string ActiveTabId { get; set; }
        public Dictionary<string, double> VerticalScrollOffsets { get; set; }
        public Dictionary<string, double> HorizontalScrollOffsets { get; set; }

        public WorkspaceLayoutSnapshot()
        {
            Mode = SplitLayoutMode.Single;
            SplitRatio = 0.5;
            Pane0TabId = "";
            Pane1TabId = "";
            ActivePaneIndex = 0;
            ActiveTabId = "";
            VerticalScrollOffsets = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            HorizontalScrollOffsets = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class TabItemModel
    {
        public string Id { get; private set; }
        public string PluginKey { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string ModeBadge { get; set; }
        public string IconGeoKey { get; set; }
        public string HelpTopicId { get; set; }
        public bool Closable { get; set; }
        public bool IsBusy { get; set; }
        public bool IsHelpTab { get; set; }
        public FrameworkElement View { get; set; }
        public object Tag { get; set; }
        public DateTime LastActivatedAt { get; set; }

        public TabItemModel(string id, string pluginKey, string title, FrameworkElement view)
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id;
            PluginKey = pluginKey ?? "";
            Title = title ?? "";
            Subtitle = "";
            ModeBadge = "";
            IconGeoKey = "IconGeoExt";
            HelpTopicId = "";
            Closable = true;
            View = view;
            LastActivatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// 7.0 Clean Single-Pane Pill Tab Host:
    /// - Borderless pill tabs (H=30, R=15) with horizontal drag-to-reorder, middle-click close,
    ///   and clean context menu ("关闭标签" / "关闭其他标签").
    /// - Single-pane direct ContentControl hosting (split-screen completely removed for a calm,
    ///   clutter-free workspace inside the rounded WorkspaceDrawerFrame card).
    /// - Preserves live FrameworkElement instances &amp; scroll positions across Compact &lt;-&gt; Workspace switches.
    /// - Single reusable F1 Help tab that remembers and restores the previous tool tab on close.
    /// </summary>
    public sealed class TabSplitHost
    {
        private sealed class TabVisualSlot
        {
            public TabItemModel Model;
            public Border Root;
            public Ellipse BusyDot;
            public TextBlock TitleText;
            public Button CloseBtn;
            public bool IsHovered;
        }

        private readonly Panel _tabStripPanel;
        private readonly Grid _workspaceHost;
        private readonly List<TabItemModel> _tabs = new List<TabItemModel>();
        private readonly Dictionary<string, TabVisualSlot> _tabSlots = new Dictionary<string, TabVisualSlot>(StringComparer.OrdinalIgnoreCase);

        private ContentControl _bodyHost;
        private Border _tabInsertMarker;

        private TabItemModel _activeTab;
        private string _previousTabBeforeHelpId;

        // Horizontal tab-strip reorder drag state (zero-lag direct mouse tracking)
        private TabItemModel _dragCandidate;
        private UIElement _dragCaptureElement;
        private Point _dragStartOnWindow;
        private bool _isDraggingTab;
        private int _dragInsertIndex = -1;

        public event Action<TabItemModel> ActiveTabChanged;
        public event Func<TabItemModel, bool> TabClosing;
        public event Action<TabItemModel> TabClosed;
        public event Action<SplitLayoutMode> LayoutChanged;

        public SplitLayoutMode Mode { get { return SplitLayoutMode.Single; } }
        public int ActivePaneIndex { get { return 0; } }
        public double SplitRatio { get { return 0.5; } }
        public TabItemModel Pane0Tab { get { return _activeTab; } }
        public TabItemModel Pane1Tab { get { return null; } }
        public bool IsHelpSplitRestorePending { get { return !string.IsNullOrEmpty(_previousTabBeforeHelpId); } }

        public IList<TabItemModel> Tabs
        {
            get { return _tabs.AsReadOnly(); }
        }

        public TabItemModel ActiveTab
        {
            get { return _activeTab; }
        }

        public TabSplitHost(Panel tabStripPanel, Grid workspaceHost)
        {
            if (tabStripPanel == null) throw new ArgumentNullException("tabStripPanel");
            if (workspaceHost == null) throw new ArgumentNullException("workspaceHost");
            _tabStripPanel = tabStripPanel;
            _workspaceHost = workspaceHost;
            BuildWorkspaceVisuals();
        }

        private void BuildWorkspaceVisuals()
        {
            _workspaceHost.Children.Clear();

            _bodyHost = new ContentControl
            {
                Focusable = false,
                Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                SnapsToDevicePixels = true
            };
            _workspaceHost.Children.Add(_bodyHost);

            // Tab reorder insertion marker (2px crisp indicator)
            _tabInsertMarker = new Border
            {
                Width = 2,
                Height = 18,
                CornerRadius = new CornerRadius(1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(-2, 0, 4, 0),
                IsHitTestVisible = false
            };
            _tabInsertMarker.SetResourceReference(Border.BackgroundProperty, "TextPrimaryBrush");

            // Mouse wheel horizontal scroll when many tabs overflow
            var tabScroll = _tabStripPanel.Parent as ScrollViewer;
            if (tabScroll != null)
            {
                tabScroll.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
                {
                    tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta * 0.5);
                    e.Handled = true;
                };
            }
        }

        // ==================== Layout Snapshot Save & Restore (Compact <-> Workspace) ====================

        public WorkspaceLayoutSnapshot CaptureLayoutSnapshot()
        {
            var snap = new WorkspaceLayoutSnapshot
            {
                Mode = SplitLayoutMode.Single,
                SplitRatio = 0.5,
                Pane0TabId = _activeTab != null ? _activeTab.Id : "",
                Pane1TabId = "",
                ActivePaneIndex = 0,
                ActiveTabId = _activeTab != null ? _activeTab.Id : ""
            };
            CaptureTabScrollOffset(_activeTab, snap);
            return snap;
        }

        public bool RestoreLayoutSnapshot(WorkspaceLayoutSnapshot snapshot)
        {
            if (snapshot == null || _tabs.Count == 0)
                return false;

            TabItemModel active = FindTab(snapshot.ActiveTabId)
                ?? FindTab(snapshot.Pane0TabId)
                ?? PickFallbackTab(null, 0);

            _activeTab = active;

            RebuildTabStrip();
            MountActiveView(false);
            RefreshTabStripVisuals();

            RestoreTabScrollOffset(_activeTab, snapshot);
            RaiseActiveTabChanged();
            return true;
        }

        public void RestoreScrollOffsetForTab(string tabId, WorkspaceLayoutSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrEmpty(tabId)) return;
            RestoreTabScrollOffset(FindTab(tabId), snapshot);
        }

        private static void CaptureTabScrollOffset(TabItemModel tab, WorkspaceLayoutSnapshot snap)
        {
            if (tab == null || tab.View == null || snap == null) return;
            ScrollViewer sv = FindPrimaryScrollViewer(tab.View);
            if (sv == null) return;
            snap.VerticalScrollOffsets[tab.Id] = sv.VerticalOffset;
            snap.HorizontalScrollOffsets[tab.Id] = sv.HorizontalOffset;
        }

        private static void RestoreTabScrollOffset(TabItemModel tab, WorkspaceLayoutSnapshot snap)
        {
            if (tab == null || tab.View == null || snap == null) return;
            double vOff = 0.0;
            double hOff = 0.0;
            bool hasV = snap.VerticalScrollOffsets != null && snap.VerticalScrollOffsets.TryGetValue(tab.Id, out vOff);
            bool hasH = snap.HorizontalScrollOffsets != null && snap.HorizontalScrollOffsets.TryGetValue(tab.Id, out hOff);
            if (!hasV && !hasH) return;

            ScrollViewer sv = FindPrimaryScrollViewer(tab.View);
            if (sv == null) return;
            if (hasV && vOff > 0.1) sv.ScrollToVerticalOffset(vOff);
            if (hasH && hOff > 0.1) sv.ScrollToHorizontalOffset(hOff);
        }

        private static ScrollViewer FindPrimaryScrollViewer(DependencyObject root)
        {
            if (root == null) return null;
            ScrollViewer direct = root as ScrollViewer;
            if (direct != null) return direct;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                ScrollViewer found = FindPrimaryScrollViewer(VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }
            return null;
        }

        public void DetachViewFromHost(FrameworkElement view)
        {
            if (view == null || _bodyHost == null) return;
            if (ReferenceEquals(_bodyHost.Content, view))
                _bodyHost.Content = null;
        }

        // ==================== Tab Lifecycle ====================

        public TabItemModel FindTab(string tabId)
        {
            if (string.IsNullOrEmpty(tabId)) return null;
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (string.Equals(_tabs[i].Id, tabId, StringComparison.OrdinalIgnoreCase))
                    return _tabs[i];
            }
            return null;
        }

        public TabItemModel FindMostRecentTabByPlugin(string pluginKey)
        {
            if (string.IsNullOrEmpty(pluginKey)) return null;
            TabItemModel best = null;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (!string.Equals(t.PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (best == null || t.LastActivatedAt >= best.LastActivatedAt)
                    best = t;
            }
            return best;
        }

        public void AddTab(TabItemModel tab, bool activate, int? targetPane = null)
        {
            if (tab == null) return;
            var existing = FindTab(tab.Id);
            if (existing != null)
            {
                if (activate) ActivateTab(existing.Id, null);
                return;
            }
            _tabs.Add(tab);
            RebuildTabStrip();
            if (activate || _activeTab == null)
                ActivateTab(tab.Id, null);
        }

        public void ActivateTab(string tabId, int? targetPane = null)
        {
            var tab = FindTab(tabId);
            if (tab == null) return;

            bool changed = !ReferenceEquals(_activeTab, tab);
            tab.LastActivatedAt = DateTime.UtcNow;
            _activeTab = tab;

            if (!tab.IsHelpTab)
                _previousTabBeforeHelpId = null;

            MountActiveView(changed);
            RefreshTabStripVisuals();
            BringTabIntoView(tab.Id);
            RaiseActiveTabChanged();
        }

        public bool CloseTab(string tabId, bool force = false)
        {
            var tab = FindTab(tabId);
            if (tab == null) return false;
            if (!force && !tab.Closable) return false;
            if (!force && TabClosing != null && !TabClosing(tab)) return false;

            bool closingHelp = tab.IsHelpTab;
            string restoreId = closingHelp ? _previousTabBeforeHelpId : null;
            if (closingHelp) _previousTabBeforeHelpId = null;

            DetachViewFromHost(tab.View);

            int oldIdx = _tabs.IndexOf(tab);
            _tabs.Remove(tab);

            if (ReferenceEquals(_activeTab, tab))
            {
                TabItemModel next = !string.IsNullOrEmpty(restoreId) ? FindTab(restoreId) : null;
                _activeTab = next ?? PickFallbackTab(null, oldIdx);
            }

            RebuildTabStrip();
            MountActiveView(false);
            RefreshTabStripVisuals();

            if (TabClosed != null) TabClosed(tab);
            RaiseActiveTabChanged();
            return true;
        }

        private TabItemModel PickFallbackTab(TabItemModel exclude, int preferredIndex)
        {
            TabItemModel best = null;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t == exclude) continue;
                if (best == null || t.LastActivatedAt > best.LastActivatedAt)
                    best = t;
            }
            if (best != null) return best;
            if (preferredIndex >= 0 && preferredIndex < _tabs.Count && _tabs[preferredIndex] != exclude)
                return _tabs[preferredIndex];
            return null;
        }

        public void UpdateTabMetadata(string tabId, string title, string subtitle, string modeBadge, bool? isBusy)
        {
            var tab = FindTab(tabId);
            if (tab == null) return;
            if (title != null) tab.Title = title;
            if (subtitle != null) tab.Subtitle = subtitle;
            if (modeBadge != null) tab.ModeBadge = modeBadge;
            if (isBusy.HasValue) tab.IsBusy = isBusy.Value;

            TabVisualSlot slot;
            if (_tabSlots.TryGetValue(tab.Id, out slot))
            {
                if (slot.TitleText != null) slot.TitleText.Text = tab.Title;
                if (slot.BusyDot != null) slot.BusyDot.Visibility = tab.IsBusy ? Visibility.Visible : Visibility.Collapsed;
                if (slot.Root != null)
                    slot.Root.ToolTip = string.IsNullOrEmpty(tab.Subtitle) ? tab.Title : (tab.Title + " · " + tab.Subtitle);
            }
        }

        // ==================== Single-Pane Help Tab & Compatibility Methods ====================

        public void OpenHelpTab(TabItemModel helpTab)
        {
            if (helpTab == null) return;
            helpTab.IsHelpTab = true;
            helpTab.Closable = true;
            helpTab.LastActivatedAt = DateTime.UtcNow;

            if (_activeTab != null && !_activeTab.IsHelpTab)
                _previousTabBeforeHelpId = _activeTab.Id;

            if (!_tabs.Contains(helpTab))
            {
                _tabs.Add(helpTab);
                RebuildTabStrip();
            }

            bool changed = !ReferenceEquals(_activeTab, helpTab);
            _activeTab = helpTab;
            MountActiveView(changed);
            RefreshTabStripVisuals();
            BringTabIntoView(helpTab.Id);
            RaiseActiveTabChanged();
        }

        /// <summary>
        /// Single-pane compatibility entry point (replaces legacy split help).
        /// </summary>
        public void OpenHelpInSplit(TabItemModel helpTab)
        {
            OpenHelpTab(helpTab);
        }

        /// <summary>
        /// Split-screen is disabled in 7.0; workspace stays strictly single-pane.
        /// </summary>
        public void SetSplitMode(SplitLayoutMode mode, TabItemModel secondTab = null, double? ratio = null)
        {
            if (secondTab != null && !_tabs.Contains(secondTab))
            {
                _tabs.Add(secondTab);
                RebuildTabStrip();
            }
            if (_activeTab == null && _tabs.Count > 0)
                _activeTab = _tabs[0];

            MountActiveView(false);
            RefreshTabStripVisuals();
            if (LayoutChanged != null) LayoutChanged(SplitLayoutMode.Single);
            RaiseActiveTabChanged();
        }

        public void SwapPanes() { }
        public void EqualizePanes() { }
        public void SetSplitRatio(double ratio) { }
        public void FocusPane(int paneIndex) { RefreshTabStripVisuals(); }

        public void MoveTabToPane(string tabId, int paneIndex, SplitLayoutMode? ensureSplitMode)
        {
            ActivateTab(tabId, null);
        }

        public void ReorderTab(string tabId, int targetIndex)
        {
            var tab = FindTab(tabId);
            if (tab == null) return;
            int oldIdx = _tabs.IndexOf(tab);
            if (oldIdx < 0) return;
            int clamped = Math.Max(0, Math.Min(_tabs.Count - 1, targetIndex));
            if (oldIdx == clamped) return;

            _tabs.RemoveAt(oldIdx);
            _tabs.Insert(clamped, tab);
            RebuildTabStrip();
            RefreshTabStripVisuals();
        }

        // ==================== View Mounting & Tab Strip Rendering ====================

        private static void EnsureDetachedFromAnyOtherParent(FrameworkElement view, ContentControl targetHost)
        {
            if (view == null) return;
            DependencyObject parent = LogicalTreeHelper.GetParent(view);
            if (parent == null || ReferenceEquals(parent, targetHost)) return;
            var cc = parent as ContentControl;
            if (cc != null) { cc.Content = null; return; }
            var dec = parent as Decorator;
            if (dec != null) { dec.Child = null; return; }
            var pnl = parent as Panel;
            if (pnl != null) { pnl.Children.Remove(view); }
        }

        private void MountActiveView(bool animateSwitch)
        {
            var target = _activeTab != null ? _activeTab.View : null;
            var previous = _bodyHost.Content as FrameworkElement;

            if (ReferenceEquals(previous, target))
            {
                if (target != null) target.Visibility = Visibility.Visible;
                return;
            }

            _bodyHost.Content = null;
            if (target != null)
            {
                EnsureDetachedFromAnyOtherParent(target, _bodyHost);
                _bodyHost.Content = target;
                target.Visibility = Visibility.Visible;

                // Subtle GPU-only cross-fade when switching between tabs while workspace is already visible
                if (animateSwitch && previous != null && _workspaceHost.IsVisible)
                    UiMotion.AnimateTabContentEnter(target, 110);
            }
        }

        private void RebuildTabStrip()
        {
            _tabStripPanel.Children.Clear();
            _tabSlots.Clear();

            for (int i = 0; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                var slot = CreateTabVisualSlot(tab);
                _tabSlots[tab.Id] = slot;
                _tabStripPanel.Children.Add(slot.Root);
            }
        }

        private void BringTabIntoView(string tabId)
        {
            TabVisualSlot slot;
            if (_tabSlots.TryGetValue(tabId, out slot) && slot.Root != null)
            {
                try { slot.Root.BringIntoView(); } catch { }
            }
        }

        private TabVisualSlot CreateTabVisualSlot(TabItemModel tab)
        {
            var slot = new TabVisualSlot { Model = tab };

            var border = new Border
            {
                Height = 30,
                MinWidth = 64,
                MaxWidth = 180,
                CornerRadius = new CornerRadius(15),
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(12, 0, tab.Closable ? 8 : 12, 0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true,
                ToolTip = string.IsNullOrEmpty(tab.Subtitle) ? tab.Title : (tab.Title + " · " + tab.Subtitle)
            };
            System.Windows.Automation.AutomationProperties.SetName(border, tab.Title);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var busyDot = new Ellipse
            {
                Width = 5,
                Height = 5,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = tab.IsBusy ? Visibility.Visible : Visibility.Collapsed
            };
            busyDot.SetResourceReference(Shape.FillProperty, "TextPrimaryBrush");
            Grid.SetColumn(busyDot, 0);
            row.Children.Add(busyDot);

            var titleText = new TextBlock
            {
                Text = tab.Title,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(titleText, 1);
            row.Children.Add(titleText);

            Button closeBtn = null;
            if (tab.Closable)
            {
                closeBtn = new Button
                {
                    Width = 18,
                    Height = 18,
                    Padding = new Thickness(0),
                    Margin = new Thickness(5, 0, 0, 0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "关闭标签 (中键 / Ctrl+W)",
                    Visibility = Visibility.Collapsed
                };
                Style iconCompact = UiTheme.StyleOf("IconButtonCompact");
                if (iconCompact != null) closeBtn.Style = iconCompact;
                closeBtn.Width = 18;
                closeBtn.Height = 18;
                closeBtn.Content = UiTheme.BuildStrokeIcon("IconGeoClose", 9.5, "IconMutedBrush");
                System.Windows.Automation.AutomationProperties.SetName(closeBtn, "关闭 " + tab.Title);
                closeBtn.Click += delegate(object s, RoutedEventArgs e)
                {
                    e.Handled = true;
                    CloseTab(tab.Id, false);
                };
                Grid.SetColumn(closeBtn, 2);
                row.Children.Add(closeBtn);
            }

            border.Child = row;
            border.ContextMenu = BuildTabContextMenu(tab);

            border.MouseEnter += delegate
            {
                slot.IsHovered = true;
                RefreshSingleTabVisual(slot);
            };
            border.MouseLeave += delegate
            {
                slot.IsHovered = false;
                RefreshSingleTabVisual(slot);
            };
            border.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle && tab.Closable)
                {
                    e.Handled = true;
                    CloseTab(tab.Id, false);
                }
            };
            border.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsClickInsideButton(e.OriginalSource as DependencyObject, border)) return;
                e.Handled = true;
                ActivateTab(tab.Id, null);
                BeginPotentialTabDrag(tab, border, e);
            };
            border.MouseMove += OnTabDragMouseMove;
            border.MouseLeftButtonUp += OnTabDragMouseUp;
            border.LostMouseCapture += delegate { CancelTabDrag(); };

            slot.Root = border;
            slot.BusyDot = busyDot;
            slot.TitleText = titleText;
            slot.CloseBtn = closeBtn;
            return slot;
        }

        private ContextMenu BuildTabContextMenu(TabItemModel tab)
        {
            var menu = new ContextMenu();

            if (tab.Closable)
            {
                var closeItem = new MenuItem { Header = "关闭标签" };
                closeItem.Click += delegate { CloseTab(tab.Id, false); };
                menu.Items.Add(closeItem);
            }

            var closeOthers = new MenuItem { Header = "关闭其他标签" };
            closeOthers.Click += delegate
            {
                var ids = _tabs.Where(t => t != tab && t.Closable).Select(t => t.Id).ToList();
                for (int i = 0; i < ids.Count; i++) CloseTab(ids[i], false);
            };
            menu.Items.Add(closeOthers);

            menu.Opened += delegate
            {
                closeOthers.IsEnabled = _tabs.Any(t => t != tab && t.Closable);
            };

            return menu;
        }

        private static bool IsClickInsideButton(DependencyObject src, DependencyObject stopAt)
        {
            var cur = src;
            while (cur != null && cur != stopAt)
            {
                if (cur is ButtonBase) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        // ==================== Horizontal Tab Reorder Drag (No Split Drop Zones) ====================

        private void BeginPotentialTabDrag(TabItemModel tab, Border border, MouseButtonEventArgs e)
        {
            var win = Window.GetWindow(border);
            if (win == null) return;
            _dragCandidate = tab;
            _dragCaptureElement = border;
            _dragStartOnWindow = e.GetPosition(win);
            _isDraggingTab = false;
            _dragInsertIndex = -1;
            border.CaptureMouse();
        }

        private void OnTabDragMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragCandidate == null || _dragCaptureElement == null) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CancelTabDrag();
                return;
            }
            var win = Window.GetWindow(_dragCaptureElement);
            if (win == null) return;
            Point posWin = e.GetPosition(win);

            if (!_isDraggingTab)
            {
                if ((posWin - _dragStartOnWindow).Length < 6.0) return;
                _isDraggingTab = true;
            }

            Point posStrip = e.GetPosition(_tabStripPanel);
            UpdateTabStripInsertMarker(posStrip);
        }

        private void UpdateTabStripInsertMarker(Point posStrip)
        {
            RemoveTabInsertMarker();
            int insertIdx = _tabs.Count;
            double x = 0;
            for (int i = 0; i < _tabs.Count; i++)
            {
                TabVisualSlot slot;
                if (!_tabSlots.TryGetValue(_tabs[i].Id, out slot) || slot.Root == null) continue;
                double w = slot.Root.ActualWidth + slot.Root.Margin.Left + slot.Root.Margin.Right;
                if (posStrip.X < x + w * 0.5)
                {
                    insertIdx = i;
                    break;
                }
                x += w;
            }
            _dragInsertIndex = insertIdx;
            int childIdx = Math.Max(0, Math.Min(_tabStripPanel.Children.Count, insertIdx));
            _tabStripPanel.Children.Insert(childIdx, _tabInsertMarker);
        }

        private void RemoveTabInsertMarker()
        {
            if (_tabStripPanel.Children.Contains(_tabInsertMarker))
                _tabStripPanel.Children.Remove(_tabInsertMarker);
        }

        private void OnTabDragMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragCandidate == null) return;
            var dragged = _dragCandidate;
            bool wasDragging = _isDraggingTab;
            int insertIdx = _dragInsertIndex;

            CancelTabDrag();

            if (!wasDragging) return;

            if (insertIdx >= 0)
            {
                int oldIdx = _tabs.IndexOf(dragged);
                if (oldIdx >= 0)
                {
                    int finalIdx = insertIdx > oldIdx ? insertIdx - 1 : insertIdx;
                    ReorderTab(dragged.Id, finalIdx);
                }
            }
        }

        private void CancelTabDrag()
        {
            RemoveTabInsertMarker();
            if (_dragCaptureElement != null && _dragCaptureElement.IsMouseCaptured)
                _dragCaptureElement.ReleaseMouseCapture();
            _dragCandidate = null;
            _dragCaptureElement = null;
            _isDraggingTab = false;
            _dragInsertIndex = -1;
        }

        public void RefreshThemeVisuals()
        {
            RefreshTabStripVisuals();
        }

        private void RefreshTabStripVisuals()
        {
            foreach (var slot in _tabSlots.Values)
                RefreshSingleTabVisual(slot);
        }

        private void RefreshSingleTabVisual(TabVisualSlot slot)
        {
            if (slot == null || slot.Root == null || slot.Model == null) return;
            bool isFocusedActive = ReferenceEquals(slot.Model, _activeTab);

            if (isFocusedActive)
            {
                slot.Root.SetResourceReference(Border.BackgroundProperty, "TabActiveBg");
                slot.TitleText.FontWeight = FontWeights.Medium;
                slot.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            }
            else if (slot.IsHovered)
            {
                slot.Root.SetResourceReference(Border.BackgroundProperty, "TabHoverBg");
                slot.TitleText.FontWeight = FontWeights.Normal;
                slot.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            }
            else
            {
                slot.Root.Background = Brushes.Transparent;
                slot.TitleText.FontWeight = FontWeights.Normal;
                slot.TitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }

            if (slot.CloseBtn != null)
            {
                bool showClose = isFocusedActive || slot.IsHovered;
                slot.CloseBtn.Visibility = showClose ? Visibility.Visible : Visibility.Collapsed;
                slot.Root.Padding = new Thickness(12, 0, showClose ? 7 : 12, 0);
                slot.CloseBtn.Content = UiTheme.BuildStrokeIcon("IconGeoClose", 9.5, isFocusedActive ? "IconDefaultBrush" : "IconMutedBrush");
            }
        }

        private void RaiseActiveTabChanged()
        {
            Action<TabItemModel> h = ActiveTabChanged;
            if (h != null) h(_activeTab);
        }
    }
}
