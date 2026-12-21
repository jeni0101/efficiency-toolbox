using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Toolbox.Core
{
    /// <summary>
    /// 7.0 离线内置帮助中心视图（支持窄窗暂显与工作区 F1 分屏定位）。
    /// 支持 F1 上下文定位（NavigateToTopic）、关键词实时检索、折叠目录树与「完整阅读」切换。
    /// </summary>
    public sealed class HelpCenterView : UserControl
    {
        private readonly FrameworkElement _root;
        private readonly Button _tocToggleBtn;
        private readonly Button _fullReadToggleBtn;
        private readonly TextBlock _fullReadLabel;
        private readonly Border _tocPanel;
        private readonly TextBox _searchBox;
        private readonly TextBlock _searchPlaceholder;
        private readonly Button _clearSearchBtn;
        private readonly StackPanel _tocTreeHost;
        private readonly StackPanel _searchResultsHost;
        private readonly ScrollViewer _articleScroll;
        private readonly Button _breadcrumbRootBtn;
        private readonly Button _breadcrumbCategoryBtn;
        private readonly TextBlock _topicTitleText;
        private readonly TextBlock _topicSummaryText;
        private readonly StackPanel _stepsPanel;
        private readonly StackPanel _examplesPanel;
        private readonly TextBlock _topicNoteText;
        private readonly StackPanel _detailSectionsPanel;
        private readonly Border _relatedDivider;
        private readonly DockPanel _relatedPanel;

        private readonly HashSet<string> _expandedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HelpTopic _currentTopic;
        private bool _isTocOpen;
        private bool _isFullReadingMode;

        public event Action<string> TopicChanged;
        public event Action<bool> FullReadingModeChanged;

        public UserControl View
        {
            get { return this; }
        }

        public string CurrentTopicId
        {
            get { return _currentTopic != null ? _currentTopic.Id : ""; }
        }

        public HelpTopic CurrentTopic
        {
            get { return _currentTopic; }
        }

        public bool IsTocOpen
        {
            get { return _isTocOpen; }
            set { SetTocOpen(value, true); }
        }

        public bool IsFullReadingMode
        {
            get { return _isFullReadingMode; }
            set { SetFullReadingMode(value); }
        }

        public HelpCenterView()
            : this(null, null)
        {
        }

        public HelpCenterView(PluginManager pluginManager, string initialTopicId)
        {
            UiTheme.EnsureLoaded();
            if (Application.Current == null)
            {
                Resources.MergedDictionaries.Add(UiTheme.LoadDictionary());
            }

            if (pluginManager != null)
            {
                HelpCatalog.SyncPluginTopics(pluginManager);
            }

            _root = LoadXamlRoot("HelpCenterView.xaml");
            Content = _root;

            _tocToggleBtn = Get<Button>("TocToggleBtn");
            _fullReadToggleBtn = Get<Button>("FullReadToggleBtn");
            _fullReadLabel = Get<TextBlock>("FullReadLabel");
            _tocPanel = Get<Border>("TocPanel");
            _searchBox = Get<TextBox>("HelpSearchBox");
            _searchPlaceholder = Get<TextBlock>("HelpSearchPlaceholder");
            _clearSearchBtn = Get<Button>("ClearSearchBtn");
            _tocTreeHost = Get<StackPanel>("TocTreeHost");
            _searchResultsHost = Get<StackPanel>("SearchResultsHost");
            _articleScroll = Get<ScrollViewer>("ArticleScroll");
            _breadcrumbRootBtn = Get<Button>("BreadcrumbRootBtn");
            _breadcrumbCategoryBtn = Get<Button>("BreadcrumbCategoryBtn");
            _topicTitleText = Get<TextBlock>("TopicTitleText");
            _topicSummaryText = Get<TextBlock>("TopicSummaryText");
            _stepsPanel = Get<StackPanel>("StepsPanel");
            _examplesPanel = Get<StackPanel>("ExamplesPanel");
            _topicNoteText = Get<TextBlock>("TopicNoteText");
            _detailSectionsPanel = Get<StackPanel>("DetailSectionsPanel");
            _relatedDivider = Get<Border>("RelatedDivider");
            _relatedPanel = Get<DockPanel>("RelatedPanel");

            InitializeChromeIcons();
            WireEvents();

            HelpCatalog.CatalogChanged += OnCatalogChanged;
            UiTheme.ThemeChanged += OnThemeChanged;
            Unloaded += delegate
            {
                HelpCatalog.CatalogChanged -= OnCatalogChanged;
                UiTheme.ThemeChanged -= OnThemeChanged;
            };

            NavigateToTopic(string.IsNullOrWhiteSpace(initialTopicId) ? HelpCatalog.TopicQuickStart : initialTopicId);
        }

        public T Get<T>(string name) where T : class
        {
            return _root != null ? _root.FindName(name) as T : null;
        }

        private static FrameworkElement LoadXamlRoot(string resourceName)
        {
            Assembly asm = typeof(HelpCenterView).Assembly;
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
            Border tocIcon = Get<Border>("TocSearchIconSlot");
            if (tocIcon != null)
                tocIcon.Child = UiTheme.BuildStrokeIcon("IconGeoSearch", 14, "IconDefaultBrush");

            Border fullIcon = Get<Border>("FullReadIconSlot");
            if (fullIcon != null)
                fullIcon.Child = UiTheme.BuildStrokeIcon("IconGeoBook", 14, "IconDefaultBrush");

            if (_clearSearchBtn != null)
                UiTheme.ConfigureIconButton(_clearSearchBtn, "IconGeoClose", 11, "清空搜索", null, "IconMutedBrush");
        }

        private void WireEvents()
        {
            if (_tocToggleBtn != null)
            {
                _tocToggleBtn.Click += delegate
                {
                    SetTocOpen(!_isTocOpen, true);
                    if (_isTocOpen && _searchBox != null)
                    {
                        _searchBox.Focus();
                        _searchBox.SelectAll();
                    }
                };
            }

            if (_fullReadToggleBtn != null)
            {
                _fullReadToggleBtn.Click += delegate
                {
                    SetFullReadingMode(!_isFullReadingMode);
                };
            }

            if (_breadcrumbRootBtn != null)
            {
                _breadcrumbRootBtn.Click += delegate
                {
                    SetTocOpen(true, true);
                    if (_searchBox != null)
                        _searchBox.Text = "";
                };
            }

            if (_breadcrumbCategoryBtn != null)
            {
                _breadcrumbCategoryBtn.Click += delegate
                {
                    if (_currentTopic != null && !string.IsNullOrWhiteSpace(_currentTopic.CategoryId))
                        _expandedCategories.Add(_currentTopic.CategoryId);
                    SetTocOpen(true, true);
                    RebuildTocTree();
                };
            }

            if (_searchBox != null)
            {
                _searchBox.TextChanged += delegate { OnSearchTextChanged(); };
                _searchBox.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.Key == Key.Escape)
                    {
                        if (!string.IsNullOrEmpty(_searchBox.Text))
                        {
                            _searchBox.Text = "";
                            e.Handled = true;
                        }
                        else if (_isTocOpen)
                        {
                            SetTocOpen(false, true);
                            e.Handled = true;
                        }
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
                if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    SetTocOpen(true, true);
                    if (_searchBox != null)
                    {
                        _searchBox.Focus();
                        _searchBox.SelectAll();
                    }
                    e.Handled = true;
                }
            };
        }

        private void OnCatalogChanged()
        {
            if (Dispatcher == null || Dispatcher.HasShutdownStarted)
                return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                RebuildTocTree();
                if (_searchBox != null && !string.IsNullOrWhiteSpace(_searchBox.Text))
                    RenderSearchResults(_searchBox.Text);
            }));
        }

        private void OnThemeChanged(bool isDark)
        {
            if (Dispatcher == null || Dispatcher.HasShutdownStarted)
                return;
            Action refresh = delegate
            {
                // Re-bind root surface/text resources so even detached/headless UserControl instances sync immediately
                if (_root != null)
                {
                    _root.SetResourceReference(Panel.BackgroundProperty, "SurfaceBg");
                    _root.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextPrimaryBrush");
                }
                Border hdrBar = Get<Border>("HelpHeaderBar");
                if (hdrBar != null)
                {
                    hdrBar.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
                }
                TextBlock hdrTitle = Get<TextBlock>("HelpHeaderTitle");
                if (hdrTitle != null)
                    hdrTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                if (_tocToggleBtn != null)
                    _tocToggleBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                if (_fullReadToggleBtn != null)
                    _fullReadToggleBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                if (_tocPanel != null)
                {
                    _tocPanel.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
                }
                if (_relatedDivider != null)
                    _relatedDivider.SetResourceReference(Border.BackgroundProperty, "DividerBrush");
                if (_topicTitleText != null)
                    _topicTitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                if (_topicSummaryText != null)
                    _topicSummaryText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                if (_topicNoteText != null)
                    _topicNoteText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                if (_breadcrumbRootBtn != null)
                    _breadcrumbRootBtn.SetResourceReference(Control.ForegroundProperty, "TextSecondaryBrush");
                if (_breadcrumbCategoryBtn != null)
                    _breadcrumbCategoryBtn.SetResourceReference(Control.ForegroundProperty, "TextSecondaryBrush");
                InitializeChromeIcons();
                RenderCurrentTopic();
                RebuildTocTree();
            };
            if (Dispatcher.CheckAccess())
                refresh();
            else
                Dispatcher.BeginInvoke(refresh);
        }

        public void SyncPluginTopics(PluginManager pluginManager)
        {
            if (pluginManager == null)
                return;
            HelpCatalog.SyncPluginTopics(pluginManager);
            RebuildTocTree();
        }

        /// <summary>
        /// 供宿主按 F1 或点击工具帮助入口时直接定位当前工具对应帮助主题。
        /// </summary>
        public void NavigateToTopic(string topicId)
        {
            HelpTopic topic = HelpCatalog.ResolveTopic(topicId);
            if (topic == null)
                return;

            _currentTopic = topic;
            if (!string.IsNullOrWhiteSpace(topic.CategoryId))
                _expandedCategories.Add(topic.CategoryId);

            RenderCurrentTopic();
            RebuildTocTree();

            if (_articleScroll != null)
                _articleScroll.ScrollToTop();

            Action<string> handler = TopicChanged;
            if (handler != null)
            {
                try { handler(topic.Id); } catch { }
            }
        }

        public void Search(string query)
        {
            SetTocOpen(true, false);
            if (_searchBox != null)
                _searchBox.Text = query ?? "";
            OnSearchTextChanged();
        }

        public void SetTocOpen(bool open, bool animate)
        {
            _isTocOpen = open;
            if (_tocToggleBtn != null)
                _tocToggleBtn.Tag = open ? "Active" : null;

            if (_tocPanel == null)
                return;

            if (open)
            {
                RebuildTocTree();
                if (animate)
                    UiMotion.SlideFadeIn(_tocPanel, 0, -6, UiMotion.PanelCollapseMs);
                else
                {
                    _tocPanel.Opacity = 1.0;
                    _tocPanel.Visibility = Visibility.Visible;
                }
            }
            else
            {
                if (animate && _tocPanel.Visibility == Visibility.Visible)
                    UiMotion.SlideFadeOut(_tocPanel, 0, -6, UiMotion.MenuDropdownMs, true);
                else
                    _tocPanel.Visibility = Visibility.Collapsed;
            }
        }

        public void SetFullReadingMode(bool full)
        {
            if (_isFullReadingMode == full)
                return;
            _isFullReadingMode = full;

            if (_fullReadToggleBtn != null)
                _fullReadToggleBtn.Tag = full ? "Active" : null;
            if (_fullReadLabel != null)
                _fullReadLabel.Text = full ? "精简步骤" : "完整阅读";

            UpdateFullReadingVisibility();
            RenderRelatedLinks();

            Action<bool> handler = FullReadingModeChanged;
            if (handler != null)
            {
                try { handler(full); } catch { }
            }
        }

        private void UpdateFullReadingVisibility()
        {
            if (_currentTopic == null)
                return;

            bool hasSummary = !string.IsNullOrWhiteSpace(_currentTopic.Summary);
            if (_topicSummaryText != null)
                _topicSummaryText.Visibility = (_isFullReadingMode && hasSummary) ? Visibility.Visible : Visibility.Collapsed;

            bool hasDetails = _currentTopic.DetailSections != null && _currentTopic.DetailSections.Count > 0;
            if (_detailSectionsPanel != null)
            {
                if (_isFullReadingMode && hasDetails)
                    UiMotion.FadeIn(_detailSectionsPanel, UiMotion.MenuDropdownMs);
                else
                    _detailSectionsPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void OnSearchTextChanged()
        {
            string query = _searchBox != null ? (_searchBox.Text ?? "") : "";
            bool hasQuery = !string.IsNullOrWhiteSpace(query);

            if (_searchPlaceholder != null)
                _searchPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;
            if (_clearSearchBtn != null)
                _clearSearchBtn.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;

            if (_tocTreeHost != null)
                _tocTreeHost.Visibility = hasQuery ? Visibility.Collapsed : Visibility.Visible;
            if (_searchResultsHost != null)
                _searchResultsHost.Visibility = hasQuery ? Visibility.Visible : Visibility.Collapsed;

            if (hasQuery)
                RenderSearchResults(query);
            else
                RebuildTocTree();
        }

        private void RebuildTocTree()
        {
            if (_tocTreeHost == null)
                return;
            _tocTreeHost.Children.Clear();

            IList<HelpCategoryGroup> groups = HelpCatalog.GetCategoryGroups();
            for (int i = 0; i < groups.Count; i++)
            {
                HelpCategoryGroup grp = groups[i];
                bool expanded = _expandedCategories.Contains(grp.CategoryId);

                StackPanel grpWrap = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };

                // Collapsible category header
                Button headerBtn = new Button
                {
                    Height = 28,
                    Padding = new Thickness(6, 0, 8, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Cursor = Cursors.Hand
                };
                headerBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                AutomationProperties.SetName(headerBtn, grp.Title + "（共 " + grp.Topics.Count + " 篇）");

                Grid hg = new Grid();
                hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement chev = UiTheme.BuildStrokeIcon(expanded ? "IconGeoChevronDown" : "IconGeoChevronRight", 12, "IconMutedBrush");
                chev.Margin = new Thickness(0, 0, 6, 0);
                Grid.SetColumn(chev, 0);
                hg.Children.Add(chev);

                TextBlock titleTxt = new TextBlock
                {
                    Text = grp.Title,
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                Grid.SetColumn(titleTxt, 1);
                hg.Children.Add(titleTxt);

                TextBlock countTxt = new TextBlock
                {
                    Text = grp.Topics.Count.ToString(),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center
                };
                countTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                Grid.SetColumn(countTxt, 2);
                hg.Children.Add(countTxt);

                headerBtn.Content = hg;
                string capturedCatId = grp.CategoryId;
                headerBtn.Click += delegate
                {
                    if (_expandedCategories.Contains(capturedCatId))
                        _expandedCategories.Remove(capturedCatId);
                    else
                        _expandedCategories.Add(capturedCatId);
                    RebuildTocTree();
                };
                grpWrap.Children.Add(headerBtn);

                if (expanded)
                {
                    StackPanel childList = new StackPanel { Margin = new Thickness(18, 2, 0, 4) };
                    for (int t = 0; t < grp.Topics.Count; t++)
                    {
                        HelpTopic topic = grp.Topics[t];
                        bool active = _currentTopic != null && string.Equals(_currentTopic.Id, topic.Id, StringComparison.OrdinalIgnoreCase);

                        Button itemBtn = new Button
                        {
                            Height = 28,
                            Padding = new Thickness(10, 0, 10, 0),
                            Margin = new Thickness(0, 1, 0, 1),
                            HorizontalContentAlignment = HorizontalAlignment.Left,
                            Tag = active ? "Active" : null
                        };
                        itemBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
                        if (active)
                        {
                            itemBtn.SetResourceReference(Button.BackgroundProperty, "SelectedBg");
                            itemBtn.SetResourceReference(Button.ForegroundProperty, "TextPrimaryBrush");
                            itemBtn.FontWeight = FontWeights.Medium;
                        }
                        itemBtn.Content = new TextBlock
                        {
                            Text = topic.Title,
                            FontSize = 12.5,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center
                        };

                        string targetId = topic.Id;
                        itemBtn.Click += delegate
                        {
                            NavigateToTopic(targetId);
                            SetTocOpen(false, true);
                        };
                        childList.Children.Add(itemBtn);
                    }
                    grpWrap.Children.Add(childList);
                }

                _tocTreeHost.Children.Add(grpWrap);
            }
        }

        private void RenderSearchResults(string query)
        {
            if (_searchResultsHost == null)
                return;
            _searchResultsHost.Children.Clear();

            List<HelpSearchHit> hits = HelpCatalog.Search(query);
            if (hits.Count == 0)
            {
                TextBlock empty = new TextBlock
                {
                    Text = "未找到与“" + query.Trim() + "”相关的帮助主题，请尝试其他关键词。",
                    FontSize = 12.5,
                    Margin = new Thickness(6, 12, 6, 12),
                    TextWrapping = TextWrapping.Wrap
                };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                _searchResultsHost.Children.Add(empty);
                return;
            }

            for (int i = 0; i < hits.Count; i++)
            {
                HelpSearchHit hit = hits[i];
                Button btn = new Button
                {
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 4),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Height = double.NaN
                };
                btn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButton");

                StackPanel sp = new StackPanel();
                DockPanel top = new DockPanel();
                TextBlock title = new TextBlock
                {
                    Text = hit.Topic.Title,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold
                };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                top.Children.Add(title);

                TextBlock cat = new TextBlock
                {
                    Text = hit.Topic.CategoryTitle,
                    FontSize = 11.5,
                    Margin = new Thickness(8, 0, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                cat.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                DockPanel.SetDock(cat, Dock.Right);
                top.Children.Add(cat);
                sp.Children.Add(top);

                if (!string.IsNullOrWhiteSpace(hit.Snippet))
                {
                    TextBlock snip = new TextBlock
                    {
                        Text = hit.Snippet,
                        FontSize = 12,
                        Margin = new Thickness(0, 3, 0, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    snip.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    sp.Children.Add(snip);
                }

                btn.Content = sp;
                string targetId = hit.Topic.Id;
                btn.Click += delegate
                {
                    NavigateToTopic(targetId);
                    SetTocOpen(false, true);
                };
                _searchResultsHost.Children.Add(btn);
            }
        }

        private void RenderCurrentTopic()
        {
            if (_currentTopic == null)
                return;

            if (_breadcrumbCategoryBtn != null)
                _breadcrumbCategoryBtn.Content = string.IsNullOrWhiteSpace(_currentTopic.CategoryTitle) ? "帮助主题" : _currentTopic.CategoryTitle;

            if (_topicTitleText != null)
                _topicTitleText.Text = _currentTopic.Title ?? "";

            if (_topicSummaryText != null)
                _topicSummaryText.Text = _currentTopic.Summary ?? "";

            // 1. Numbered Short Steps (1 / 2 / 3)
            if (_stepsPanel != null)
            {
                _stepsPanel.Children.Clear();
                if (_currentTopic.Steps != null && _currentTopic.Steps.Count > 0)
                {
                    _stepsPanel.Visibility = Visibility.Visible;
                    for (int i = 0; i < _currentTopic.Steps.Count; i++)
                    {
                        Grid row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        TextBlock num = new TextBlock
                        {
                            Text = (i + 1).ToString(),
                            FontSize = 13.5,
                            FontWeight = FontWeights.Medium,
                            VerticalAlignment = VerticalAlignment.Top,
                            Margin = new Thickness(0, 1, 0, 0)
                        };
                        num.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                        Grid.SetColumn(num, 0);
                        row.Children.Add(num);

                        TextBlock stepTxt = new TextBlock
                        {
                            Text = _currentTopic.Steps[i],
                            FontSize = 13.5,
                            LineHeight = 21,
                            TextWrapping = TextWrapping.Wrap,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        stepTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                        Grid.SetColumn(stepTxt, 1);
                        row.Children.Add(stepTxt);

                        _stepsPanel.Children.Add(row);
                    }
                }
                else
                {
                    _stepsPanel.Visibility = Visibility.Collapsed;
                }
            }

            // 2. Visual Example Cards
            if (_examplesPanel != null)
            {
                _examplesPanel.Children.Clear();
                if (_currentTopic.Examples != null && _currentTopic.Examples.Count > 0)
                {
                    _examplesPanel.Visibility = Visibility.Visible;
                    for (int i = 0; i < _currentTopic.Examples.Count; i++)
                    {
                        UIElement card = BuildExampleCard(_currentTopic.Examples[i]);
                        if (card != null)
                            _examplesPanel.Children.Add(card);
                    }
                }
                else
                {
                    _examplesPanel.Visibility = Visibility.Collapsed;
                }
            }

            // 3. Concise Note
            if (_topicNoteText != null)
            {
                if (!string.IsNullOrWhiteSpace(_currentTopic.Note))
                {
                    _topicNoteText.Text = _currentTopic.Note;
                    _topicNoteText.Visibility = Visibility.Visible;
                }
                else
                {
                    _topicNoteText.Text = "";
                    _topicNoteText.Visibility = Visibility.Collapsed;
                }
            }

            // 4. Full Reading Detail Sections
            if (_detailSectionsPanel != null)
            {
                _detailSectionsPanel.Children.Clear();
                if (_currentTopic.DetailSections != null && _currentTopic.DetailSections.Count > 0)
                {
                    Border topSep = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 14) };
                    topSep.SetResourceReference(Border.BackgroundProperty, "BorderBrushSubtle");
                    _detailSectionsPanel.Children.Add(topSep);

                    for (int i = 0; i < _currentTopic.DetailSections.Count; i++)
                    {
                        HelpDetailSection sec = _currentTopic.DetailSections[i];
                        if (sec == null) continue;

                        if (!string.IsNullOrWhiteSpace(sec.Heading))
                        {
                            TextBlock h = new TextBlock
                            {
                                Text = sec.Heading,
                                FontSize = 14,
                                FontWeight = FontWeights.SemiBold,
                                Margin = new Thickness(0, i == 0 ? 0 : 12, 0, 8),
                                TextWrapping = TextWrapping.Wrap
                            };
                            h.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                            _detailSectionsPanel.Children.Add(h);
                        }

                        if (sec.Bullets != null)
                        {
                            for (int b = 0; b < sec.Bullets.Count; b++)
                            {
                                Grid brow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                                brow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                                brow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                                TextBlock dot = new TextBlock
                                {
                                    Text = "•",
                                    FontSize = 13,
                                    VerticalAlignment = VerticalAlignment.Top,
                                    Margin = new Thickness(2, 0, 0, 0)
                                };
                                dot.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                                Grid.SetColumn(dot, 0);
                                brow.Children.Add(dot);

                                TextBlock bt = new TextBlock
                                {
                                    Text = sec.Bullets[b],
                                    FontSize = 13,
                                    LineHeight = 20,
                                    TextWrapping = TextWrapping.Wrap
                                };
                                bt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                                Grid.SetColumn(bt, 1);
                                brow.Children.Add(bt);

                                _detailSectionsPanel.Children.Add(brow);
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(sec.CodeBlock))
                        {
                            _detailSectionsPanel.Children.Add(BuildCodeCard("", sec.CodeBlock));
                        }
                    }
                }
            }

            UpdateFullReadingVisibility();

            // 5. Related Topic Links
            RenderRelatedLinks();
        }

        private UIElement BuildExampleCard(HelpExampleCard card)
        {
            if (card == null)
                return null;

            if (string.Equals(card.Kind, "flow", StringComparison.OrdinalIgnoreCase) && card.Flow != null)
                return BuildFlowCard(card.Flow);

            if (string.Equals(card.Kind, "shortcuts", StringComparison.OrdinalIgnoreCase))
                return BuildShortcutsCard(card.Caption, card.Items);

            if (string.Equals(card.Kind, "code", StringComparison.OrdinalIgnoreCase))
                return BuildCodeCard(card.Caption, card.CodeText);

            return BuildSpecCard(card.Caption, card.Items);
        }

        private static UIElement BuildFlowCard(HelpExamplePair flow)
        {
            Border box = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            box.SetResourceReference(Border.BackgroundProperty, "InputBg");

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock leftLbl = new TextBlock { Text = flow.LeftLabel, FontSize = 12 };
            leftLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            left.Children.Add(leftLbl);

            TextBlock leftVal = new TextBlock
            {
                Text = flow.LeftValue,
                FontSize = 13,
                FontFamily = new FontFamily("Consolas, Segoe UI, Microsoft YaHei UI"),
                FontWeight = FontWeights.Normal,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            leftVal.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            left.Children.Add(leftVal);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            FrameworkElement arrow = UiTheme.BuildStrokeIcon("IconGeoChevronRight", 14, "IconMutedBrush");
            arrow.Margin = new Thickness(12, 0, 12, 0);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(arrow, 1);
            g.Children.Add(arrow);

            StackPanel right = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            TextBlock rightLbl = new TextBlock
            {
                Text = flow.RightLabel,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            rightLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            right.Children.Add(rightLbl);

            TextBlock rightVal = new TextBlock
            {
                Text = flow.RightValue,
                FontSize = 13,
                FontFamily = new FontFamily("Consolas, Segoe UI, Microsoft YaHei UI"),
                FontWeight = flow.HighlightRight ? FontWeights.Medium : FontWeights.Normal,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            rightVal.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            right.Children.Add(rightVal);
            Grid.SetColumn(right, 2);
            g.Children.Add(right);

            box.Child = g;
            return box;
        }

        private static UIElement BuildSpecCard(string caption, List<HelpKeyValueItem> items)
        {
            Border box = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            box.SetResourceReference(Border.BackgroundProperty, "InputBg");

            StackPanel sp = new StackPanel();
            if (!string.IsNullOrWhiteSpace(caption))
            {
                TextBlock cap = new TextBlock
                {
                    Text = caption,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                cap.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                sp.Children.Add(cap);
            }

            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    Border row = new Border
                    {
                        BorderThickness = i < items.Count - 1 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                        Padding = new Thickness(0, i == 0 ? 2 : 7, 0, i == items.Count - 1 ? 2 : 7)
                    };
                    row.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");

                    Grid g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    TextBlock k = new TextBlock
                    {
                        Text = items[i].Key,
                        FontSize = 12.5,
                        FontWeight = FontWeights.Medium,
                        Margin = new Thickness(0, 0, 10, 0),
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Top
                    };
                    k.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    Grid.SetColumn(k, 0);
                    g.Children.Add(k);

                    TextBlock v = new TextBlock
                    {
                        Text = items[i].Value,
                        FontSize = 12.5,
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 19,
                        VerticalAlignment = VerticalAlignment.Top
                    };
                    v.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    Grid.SetColumn(v, 1);
                    g.Children.Add(v);

                    row.Child = g;
                    sp.Children.Add(row);
                }
            }

            box.Child = sp;
            return box;
        }

        private static UIElement BuildShortcutsCard(string caption, List<HelpKeyValueItem> items)
        {
            Border box = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            box.SetResourceReference(Border.BackgroundProperty, "InputBg");

            StackPanel sp = new StackPanel();
            if (!string.IsNullOrWhiteSpace(caption))
            {
                TextBlock cap = new TextBlock
                {
                    Text = caption,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                cap.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                sp.Children.Add(cap);
            }

            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    Border row = new Border
                    {
                        BorderThickness = i < items.Count - 1 ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                        Padding = new Thickness(0, 7, 0, 7)
                    };
                    row.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");

                    Grid g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    TextBlock desc = new TextBlock
                    {
                        Text = items[i].Value,
                        FontSize = 12.5,
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 10, 0)
                    };
                    desc.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    Grid.SetColumn(desc, 0);
                    g.Children.Add(desc);

                    Border keyCap = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(8, 3, 8, 3),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    keyCap.SetResourceReference(Border.BackgroundProperty, "SelectedBg");

                    TextBlock keyTxt = new TextBlock
                    {
                        Text = items[i].Key,
                        FontSize = 11.5,
                        FontFamily = new FontFamily("Consolas, Segoe UI"),
                        FontWeight = FontWeights.Normal
                    };
                    keyTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    keyCap.Child = keyTxt;
                    Grid.SetColumn(keyCap, 1);
                    g.Children.Add(keyCap);

                    row.Child = g;
                    sp.Children.Add(row);
                }
            }

            box.Child = sp;
            return box;
        }

        private UIElement BuildCodeCard(string caption, string codeText)
        {
            Border box = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            box.SetResourceReference(Border.BackgroundProperty, "InputBg");

            StackPanel sp = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock cap = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(caption) ? "命令示例" : caption,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            cap.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(cap, 0);
            hdr.Children.Add(cap);

            Button copyBtn = new Button
            {
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11.5
            };
            copyBtn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
            StackPanel copyContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement copyIcon = UiTheme.BuildStrokeIcon("IconGeoCopy", 12, "IconDefaultBrush");
            copyIcon.Margin = new Thickness(0, 0, 5, 0);
            copyContent.Children.Add(copyIcon);
            copyContent.Children.Add(new TextBlock { Text = "复制", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            copyBtn.Content = copyContent;
            AutomationProperties.SetName(copyBtn, "复制命令示例");
            string textToCopy = codeText ?? "";
            copyBtn.Click += delegate
            {
                try
                {
                    Clipboard.SetText(textToCopy);
                    UiFeedback.ToastSuccess("已复制到剪贴板", Window.GetWindow(this));
                }
                catch
                {
                    UiFeedback.ToastWarning("复制失败，请手动选中复制", Window.GetWindow(this));
                }
            };
            Grid.SetColumn(copyBtn, 1);
            hdr.Children.Add(copyBtn);
            sp.Children.Add(hdr);

            TextBox codeBox = new TextBox
            {
                Text = textToCopy,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                IsReadOnly = true
            };
            codeBox.SetResourceReference(FrameworkElement.StyleProperty, "BorderlessReadOnlyTextBox");
            codeBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
            sp.Children.Add(codeBox);

            box.Child = sp;
            return box;
        }

        private void RenderRelatedLinks()
        {
            if (_relatedPanel == null || _relatedDivider == null)
                return;

            _relatedPanel.Children.Clear();
            List<HelpTopic> related = new List<HelpTopic>();
            if (_currentTopic != null && _currentTopic.RelatedTopicIds != null)
            {
                for (int i = 0; i < _currentTopic.RelatedTopicIds.Count; i++)
                {
                    HelpTopic rel = HelpCatalog.GetTopic(_currentTopic.RelatedTopicIds[i]);
                    if (rel != null && !string.Equals(rel.Id, _currentTopic.Id, StringComparison.OrdinalIgnoreCase))
                        related.Add(rel);
                }
            }

            if (related.Count == 0)
            {
                _relatedDivider.Visibility = Visibility.Collapsed;
                _relatedPanel.Visibility = Visibility.Collapsed;
                return;
            }

            _relatedDivider.Visibility = Visibility.Visible;
            _relatedPanel.Visibility = Visibility.Visible;

            // First related topic sits cleanly right-aligned like sketch 10: "修改每箱数量  ›"
            HelpTopic primary = related[0];
            Button primaryBtn = BuildRelatedLinkButton(primary, true);
            DockPanel.SetDock(primaryBtn, Dock.Right);
            _relatedPanel.Children.Add(primaryBtn);

            if (_isFullReadingMode && related.Count > 1)
            {
                WrapPanel secondaryWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                for (int i = 1; i < related.Count; i++)
                {
                    Button secBtn = BuildRelatedLinkButton(related[i], false);
                    secBtn.Margin = new Thickness(0, 0, 8, 4);
                    secondaryWrap.Children.Add(secBtn);
                }
                DockPanel.SetDock(secondaryWrap, Dock.Left);
                _relatedPanel.Children.Add(secondaryWrap);
            }
        }

        private Button BuildRelatedLinkButton(HelpTopic target, bool primary)
        {
            Button btn = new Button
            {
                Height = 28,
                Padding = new Thickness(8, 0, 8, 0),
                Cursor = Cursors.Hand
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "GhostButtonCompact");
            AutomationProperties.SetName(btn, "跳转到帮助主题：" + target.Title);

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock label = new TextBlock
            {
                Text = target.Title,
                FontSize = primary ? 13 : 12,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, primary ? "TextPrimaryBrush" : "TextSecondaryBrush");
            sp.Children.Add(label);

            FrameworkElement chev = UiTheme.BuildStrokeIcon("IconGeoChevronRight", 12, primary ? "IconDefaultBrush" : "IconMutedBrush");
            chev.Margin = new Thickness(5, 0, 0, 0);
            sp.Children.Add(chev);

            btn.Content = sp;
            string targetId = target.Id;
            btn.Click += delegate { NavigateToTopic(targetId); };
            return btn;
        }
    }
}
