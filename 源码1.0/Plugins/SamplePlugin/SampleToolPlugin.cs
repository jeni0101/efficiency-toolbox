using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Toolbox.Core;

namespace Toolbox.SamplePlugin
{
    /// <summary>
    /// 提效工具箱 1.0 标准外部插件范例（不默认编入主 exe，可单独编译为 Plugins\SampleToolPlugin.dll）。
    /// 完整演示：
    /// 1. 基于 ToolTaskContext 的多开任务完全状态隔离；
    /// 2. 声明式默认值 Schema、严格校验与“设为默认仅影响新建任务”；
    /// 3. 注册内置帮助主题（按 F1 直达）；
    /// 4. 严格遵循 1.0 柔和圆角令牌（DynamicResource）、双主题实时切换与零私有模板约束。
    /// </summary>
    public sealed class SampleToolPlugin : ToolPluginBase
    {
        public const string PluginKeyName = "sample_tool";
        public const string HelpTopicOverviewId = "sample-overview";

        private readonly PluginDescriptor _descriptor;

        public SampleToolPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = PluginKeyName,
                Name = "标签清单示例",
                Category = PluginCategory.External,
                Summary = "演示多开任务隔离、默认值注册、AI 预填与 F1 帮助主题注册的标准插件示例",
                IconGeoKey = "IconGeoExt",
                EmptyIconGeoKey = "IconGeoExt",
                EmptyHintText = "点击「生成预览」测试多开任务独立状态",
                HelpTopicId = HelpTopicOverviewId,
                Shortcut = "",
                Keywords = new string[] { "示例", "插件", "多开", "隔离", "sample" },
                SupportedExtensions = new string[0],
                Order = 95,
                Version = "1.0.0",
                IsExternal = true,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        public override PluginDescriptor Descriptor
        {
            get { return _descriptor; }
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new SampleToolSession(context, this);
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            List<PluginSettingSchema> list = new List<PluginSettingSchema>();
            list.Add(new PluginSettingSchema
            {
                Key = "scale",
                Label = "默认倍率",
                Group = "基础参数",
                Description = "仅用于新建示例任务，不影响已打开标签",
                Kind = PluginSettingKind.Choice,
                DefaultValue = 20,
                RequiresManualSave = true,
                Options = new List<PluginSettingOption>
                {
                    new PluginSettingOption(20, "20× 高清"),
                    new PluginSettingOption(10, "10× 标准"),
                    new PluginSettingOption(5, "5× 快速"),
                    new PluginSettingOption(1, "1× 原大")
                }
            });
            list.Add(new PluginSettingSchema
            {
                Key = "prefix",
                Label = "默认批次前缀",
                Group = "基础参数",
                Description = "用于拼接输出清单编号前缀（必填）",
                Kind = PluginSettingKind.Text,
                DefaultValue = "LOT",
                Required = true,
                RequiresManualSave = true
            });
            list.Add(new PluginSettingSchema
            {
                Key = "batchLimit",
                Label = "单批上限数量",
                Group = "基础参数",
                Description = "允许范围 1 至 500",
                Kind = PluginSettingKind.Integer,
                DefaultValue = 50,
                MinValue = 1,
                MaxValue = 500,
                Unit = "条",
                Required = true,
                RequiresManualSave = true
            });
            list.Add(new PluginSettingSchema
            {
                Key = "livePreview",
                Label = "实时刷新摘要",
                Group = "输出选项",
                Description = "即时改变界面预览行为，使用开关控件",
                Kind = PluginSettingKind.Toggle,
                DefaultValue = true,
                RequiresManualSave = true
            });
            list.Add(new PluginSettingSchema
            {
                Key = "exportSummary",
                Label = "执行时附带清单摘要",
                Group = "输出选项",
                Description = "执行时生效的可组合选项，使用复选框",
                Kind = PluginSettingKind.CheckBox,
                DefaultValue = false,
                RequiresManualSave = true
            });
            return list;
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            SettingsValidationResult res = base.ValidateDefaults(candidate);
            if (candidate == null)
                return res;

            object prefixObj;
            if (candidate.TryGetValue("prefix", out prefixObj))
            {
                string prefix = prefixObj == null ? "" : prefixObj.ToString().Trim();
                if (prefix.Length == 0)
                    res.AddError("prefix", "默认批次前缀不能为空。");
                else if (prefix.Length > 24)
                    res.AddError("prefix", "默认批次前缀长度不能超过 24 个字符。");
            }
            return res;
        }

        public override IList<PluginHelpTopicRegistration> GetHelpTopics()
        {
            List<PluginHelpTopicRegistration> list = new List<PluginHelpTopicRegistration>();
            list.Add(new PluginHelpTopicRegistration
            {
                TopicId = HelpTopicOverviewId,
                Category = "标签清单示例",
                Title = "示例插件：多开隔离与默认值规则",
                Summary = "演示如何在独立任务标签中调整参数并安全保存为新任务默认值。",
                Steps = new List<string>
                {
                    "点击工作区顶栏「+」或中键点击右侧图标栏中的插件图标，可同时打开多个独立的「标签清单示例」任务标签。",
                    "在任务 A 中修改倍率或前缀，仅影响任务 A 自身；新建任务 B 仍沿用全局默认值。",
                    "点击「设为默认」将当前任务参数写回插件默认值，此后新建任务 C 自动生效，已打开任务 B 保持不变。"
                },
                ExampleTitle = "多开默认值隔离验证",
                ExampleContent = "初始默认：20×\n任务 A 修改：改为 10×（新建任务 B 仍为 20×）\n任务 A 点设为默认：新建任务 C 为 10×，任务 B 仍保持 20×",
                RelatedTopicIds = new List<string> { HelpTopicIds.SettingsPlugins, HelpTopicIds.TabsSplit }
            });
            return list;
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            return new IAiTool[] { new SampleInspectAiTool(this) };
        }

        private sealed class SampleInspectAiTool : IAiTool
        {
            private readonly SampleToolPlugin _owner;

            public SampleInspectAiTool(SampleToolPlugin owner)
            {
                _owner = owner;
            }

            public string Name { get { return "sample_inspect_defaults"; } }
            public string Description { get { return "读取标签清单示例插件当前默认值配置。"; } }
            public string ParametersJsonSchema { get { return "{\"type\":\"object\",\"properties\":{}}"; } }
            public AiToolSafety Safety { get { return AiToolSafety.ReadOnly; } }
            public string PluginKey { get { return PluginKeyName; } }

            public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args)
            {
                return null;
            }

            public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
            {
                Dictionary<string, object> defaults = _owner.HostV2 != null
                    ? _owner.HostV2.GetPluginDefaults(PluginKeyName)
                    : _owner.GetFactoryDefaults();
                return AiToolResult.Ok("已读取示例插件当前默认配置。", defaults);
            }
        }
    }

    /// <summary>
    /// 单个示例任务的完全隔离会话实例。所有 UI 控件与参数状态均归属于实例本身，严禁静态共享。
    /// </summary>
    public sealed class SampleToolSession : ToolTaskSessionBase
    {
        private readonly SampleToolPlugin _plugin;
        private readonly UserControl _view;
        private readonly ComboBox _scaleCombo;
        private readonly TextBox _prefixBox;
        private readonly TextBox _batchLimitBox;
        private readonly CheckBox _livePreviewToggle;
        private readonly CheckBox _exportSummaryCheck;
        private readonly TextBlock _summaryText;
        private readonly TextBlock _validationText;
        private readonly Button _runButton;

        private int _scale;
        private string _prefix;
        private int _batchLimit;
        private bool _livePreview;
        private bool _exportSummary;
        private bool _syncing;

        public SampleToolSession(ToolTaskContext context, SampleToolPlugin plugin)
            : base(context, context.MakeTabTitle("标签清单示例"), SampleToolPlugin.HelpTopicOverviewId)
        {
            _plugin = plugin;

            // Read ONLY from this task's deep-cloned DefaultsSnapshot
            _scale = context.GetDefaultInt("scale", 20);
            _prefix = context.GetDefaultString("prefix", "LOT");
            _batchLimit = context.GetDefaultInt("batchLimit", 50);
            _livePreview = context.GetDefaultBool("livePreview", true);
            _exportSummary = context.GetDefaultBool("exportSummary", false);

            _view = new UserControl();
            _view.SetResourceReference(Control.BackgroundProperty, "AppBg");
            _view.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");

            Grid root = new Grid();
            root.Margin = new Thickness(24, 18, 24, 18);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header (7.0 typography: regular/medium weight, generous breathing room, no boxed sections)
            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
            TextBlock title = new TextBlock
            {
                Text = Title,
                FontSize = 16,
                FontWeight = FontWeights.Medium
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            header.Children.Add(title);

            TextBlock taskMeta = new TextBlock
            {
                Text = "任务 ID：" + TaskId + "（独立会话状态，修改本页参数不会影响其他标签）",
                FontSize = 12,
                Margin = new Thickness(0, 6, 0, 0)
            };
            taskMeta.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            header.Children.Add(taskMeta);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Settings section (7.0 soft spacing + DynamicResource tokens, zero hardcoded colors/non-standard radii)
            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel body = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };

            Border card = new Border
            {
                Padding = new Thickness(0, 4, 0, 4),
                Margin = new Thickness(0, 0, 0, 20)
            };
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");

            StackPanel cardStack = new StackPanel();

            _scaleCombo = new ComboBox { Width = 200, Height = 32 };
            _scaleCombo.Items.Add(new ComboBoxItem { Content = "20× 高清", Tag = 20 });
            _scaleCombo.Items.Add(new ComboBoxItem { Content = "10× 标准", Tag = 10 });
            _scaleCombo.Items.Add(new ComboBoxItem { Content = "5× 快速", Tag = 5 });
            _scaleCombo.Items.Add(new ComboBoxItem { Content = "1× 原大", Tag = 1 });
            _scaleCombo.SelectionChanged += delegate { OnInputsChanged(); };
            cardStack.Children.Add(BuildRow("导出倍率", _scaleCombo, true));

            _prefixBox = new TextBox { Width = 200, Height = 32 };
            _prefixBox.TextChanged += delegate { OnInputsChanged(); };
            cardStack.Children.Add(BuildRow("批次前缀", _prefixBox, true));

            _batchLimitBox = new TextBox { Width = 200, Height = 32 };
            _batchLimitBox.TextChanged += delegate { OnInputsChanged(); };
            cardStack.Children.Add(BuildRow("单批数量 (1–500)", _batchLimitBox, true));

            _livePreviewToggle = new CheckBox { Content = null, HorizontalAlignment = HorizontalAlignment.Right };
            _livePreviewToggle.SetResourceReference(FrameworkElement.StyleProperty, "ToggleSwitch");
            _livePreviewToggle.Checked += delegate { OnInputsChanged(); };
            _livePreviewToggle.Unchecked += delegate { OnInputsChanged(); };
            cardStack.Children.Add(BuildRow("实时刷新摘要", _livePreviewToggle, true));

            _exportSummaryCheck = new CheckBox { Content = null, HorizontalAlignment = HorizontalAlignment.Right };
            _exportSummaryCheck.Checked += delegate { OnInputsChanged(); };
            _exportSummaryCheck.Unchecked += delegate { OnInputsChanged(); };
            cardStack.Children.Add(BuildRow("执行时附带清单摘要", _exportSummaryCheck, false));

            card.Child = cardStack;
            body.Children.Add(card);

            _validationText = new TextBlock
            {
                FontSize = 12,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            _validationText.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            body.Children.Add(_validationText);

            Border previewCard = new Border
            {
                Padding = new Thickness(16, 12, 16, 12)
            };
            previewCard.SetResourceReference(Border.CornerRadiusProperty, "RadiusMenu");
            previewCard.SetResourceReference(Border.BackgroundProperty, "InputBg");
            _summaryText = new TextBlock
            {
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap
            };
            _summaryText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            previewCard.Child = _summaryText;
            body.Children.Add(previewCard);

            scroll.Content = body;
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            // Footer action bar
            Border footer = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 12, 0, 0),
                Margin = new Thickness(0, 12, 0, 0)
            };
            footer.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button setDefaultBtn = new Button
            {
                Content = "设为默认",
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 0)
            };
            setDefaultBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
            AutomationProperties.SetName(setDefaultBtn, "将当前参数设为新任务默认值");
            setDefaultBtn.Click += delegate { SaveCurrentAsDefaults(); };
            actions.Children.Add(setDefaultBtn);

            _runButton = new Button
            {
                Content = "生成预览",
                Height = 36,
                Padding = new Thickness(18, 0, 18, 0)
            };
            _runButton.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
            AutomationProperties.SetName(_runButton, "执行示例预览");
            _runButton.Click += delegate { RunPreviewAction(); };
            actions.Children.Add(_runButton);

            footer.Child = actions;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            _view.Content = root;

            SyncControlsFromState();
            RefreshSummary(true);

            if (context.InitialPrefill != null)
                ApplyPrefill(context.InitialPrefill);
        }

        public override FrameworkElement View
        {
            get { return _view; }
        }

        public int CurrentScale { get { return _scale; } }
        public string CurrentPrefix { get { return _prefix; } }
        public int CurrentBatchLimit { get { return _batchLimit; } }

        private static UIElement BuildRow(string label, FrameworkElement control, bool bottomBorder)
        {
            Border row = new Border
            {
                BorderThickness = bottomBorder ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                Padding = new Thickness(0, 10, 0, 10)
            };
            row.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);

            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            g.Children.Add(control);

            row.Child = g;
            return row;
        }

        private void SyncControlsFromState()
        {
            _syncing = true;
            try
            {
                for (int i = 0; i < _scaleCombo.Items.Count; i++)
                {
                    ComboBoxItem item = _scaleCombo.Items[i] as ComboBoxItem;
                    if (item != null && item.Tag is int && (int)item.Tag == _scale)
                    {
                        _scaleCombo.SelectedIndex = i;
                        break;
                    }
                }
                _prefixBox.Text = _prefix ?? "";
                _batchLimitBox.Text = _batchLimit.ToString(CultureInfo.InvariantCulture);
                _livePreviewToggle.IsChecked = _livePreview;
                _exportSummaryCheck.IsChecked = _exportSummary;
            }
            finally
            {
                _syncing = false;
            }
        }

        private void OnInputsChanged()
        {
            if (_syncing)
                return;

            ComboBoxItem sel = _scaleCombo.SelectedItem as ComboBoxItem;
            if (sel != null && sel.Tag is int)
                _scale = (int)sel.Tag;

            _prefix = (_prefixBox.Text ?? "").Trim();
            _livePreview = _livePreviewToggle.IsChecked == true;
            _exportSummary = _exportSummaryCheck.IsChecked == true;

            int parsedLimit;
            bool validLimit = int.TryParse((_batchLimitBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedLimit)
                && parsedLimit >= 1 && parsedLimit <= 500;
            bool validPrefix = !string.IsNullOrWhiteSpace(_prefix) && _prefix.Length <= 24;

            if (validLimit)
                _batchLimit = parsedLimit;

            _prefixBox.Tag = validPrefix ? null : "Error";
            _batchLimitBox.Tag = validLimit ? null : "Error";

            bool canRun = validLimit && validPrefix;
            _runButton.IsEnabled = canRun;

            if (!validPrefix)
            {
                _validationText.Text = "批次前缀不能为空且不超过 24 个字符。";
                _validationText.Visibility = Visibility.Visible;
            }
            else if (!validLimit)
            {
                _validationText.Text = "单批数量需为 1 至 500 之间的整数。";
                _validationText.Visibility = Visibility.Visible;
            }
            else
            {
                _validationText.Visibility = Visibility.Collapsed;
            }

            if (_livePreview)
                RefreshSummary(false);
            Subtitle = _scale + "× · " + (_prefix ?? "");
        }

        private void RefreshSummary(bool force)
        {
            if (!_livePreview && !force)
                return;
            _summaryText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "当前任务隔离参数：倍率 {0}× · 前缀 {1} · 单批 {2} 条 · 附带摘要 {3}",
                _scale,
                string.IsNullOrWhiteSpace(_prefix) ? "(未填)" : _prefix,
                _batchLimit,
                _exportSummary ? "是" : "否");
        }

        private void SaveCurrentAsDefaults()
        {
            Dictionary<string, object> snapshot = CaptureAsDefaults();
            SettingsValidationResult validation;
            if (Context.HostV2 != null)
            {
                validation = Context.HostV2.SavePluginDefaults(SampleToolPlugin.PluginKeyName, snapshot);
            }
            else if (Context.Settings != null)
            {
                Context.Settings.TryUpdatePluginDefaults(
                    SampleToolPlugin.PluginKeyName,
                    snapshot,
                    _plugin.ValidateDefaults,
                    out validation,
                    true);
            }
            else
            {
                validation = _plugin.ValidateDefaults(snapshot);
            }

            if (validation != null && !validation.IsValid)
            {
                _validationText.Text = validation.FirstError;
                _validationText.Visibility = Visibility.Visible;
                if (Context.HostV2 != null)
                    Context.HostV2.ShowToast(validation.FirstError, "error");
                return;
            }

            StatusText = "已设为新任务默认（不影响已打开标签）";
            if (Context.HostV2 != null)
                Context.HostV2.ShowToast("已将当前参数设为新建任务默认", "success");
        }

        private void RunPreviewAction()
        {
            RefreshSummary(true);
            RunState = TaskRunState.Completed;
            StatusText = "已生成 " + _batchLimit + " 条预览";
            if (Context.HostV2 != null)
                Context.HostV2.ShowToast("示例任务已刷新预览（" + _scale + "× · " + _prefix + "）", "success");
        }

        public override Dictionary<string, object> CaptureAsDefaults()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            d["scale"] = _scale;
            d["prefix"] = _prefix ?? "";
            d["batchLimit"] = (_batchLimitBox.Text ?? "").Trim();
            d["livePreview"] = _livePreview;
            d["exportSummary"] = _exportSummary;
            return d;
        }

        public override ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            if (payload == null)
                return ToolPrefillResult.Ok("");

            _syncing = true;
            try
            {
                object val;
                if (payload.Parameters != null)
                {
                    if (payload.Parameters.TryGetValue("scale", out val))
                    {
                        int sc;
                        if (OutputPathGuard.TryConvertInt(val, out sc))
                            _scale = sc;
                    }
                    if (payload.Parameters.TryGetValue("prefix", out val) && val != null)
                        _prefix = val.ToString().Trim();
                    if (payload.Parameters.TryGetValue("batchLimit", out val))
                    {
                        int lim;
                        if (OutputPathGuard.TryConvertInt(val, out lim))
                            _batchLimit = lim;
                    }
                }
            }
            finally
            {
                _syncing = false;
            }

            SyncControlsFromState();

            if (payload.HasMissingFields)
            {
                string firstMissing = payload.MissingFields[0];
                if (string.Equals(firstMissing, "batchLimit", StringComparison.OrdinalIgnoreCase))
                {
                    _batchLimitBox.Text = "";
                    _batchLimitBox.Tag = "Missing";
                    _batchLimitBox.Focus();
                }
                else if (string.Equals(firstMissing, "prefix", StringComparison.OrdinalIgnoreCase))
                {
                    _prefixBox.Text = "";
                    _prefixBox.Tag = "Missing";
                    _prefixBox.Focus();
                }
                _runButton.IsEnabled = false;
                return ToolPrefillResult.NeedsInput(firstMissing, payload.MissingFields, "请补齐缺项后再执行。");
            }

            OnInputsChanged();
            return ToolPrefillResult.Ok("已预填示例插件参数。");
        }
    }
}
