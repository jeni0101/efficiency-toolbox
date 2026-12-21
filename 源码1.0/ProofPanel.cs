using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.Core;

partial class Studio
{
    internal ProofPanel proof;
}

public sealed class ProofPanel
{
    private const double RightPanelExpandedWidth = 304.0;
    private const double DrawerCollapseBreakpoint = 760.0;
    private const double DrawerRestoreBreakpoint = 790.0;

    // High-contrast non-monochrome diff marker colors (never washed out by monochrome AccentBrush!)
    private static readonly SolidColorBrush DiffMarkerStrokeBrush = CreateFrozenBrush(Color.FromRgb(235, 77, 68));
    private static readonly SolidColorBrush DiffMarkerFillBrush = CreateFrozenBrush(Color.FromArgb(46, 235, 77, 68));
    private static readonly SolidColorBrush DiffTagFgBrush = CreateFrozenBrush(Colors.White);

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private sealed class CompareConfigSnapshot
    {
        public int Mode;
        public bool AutoAlign;
        public bool UseOcr;
        public int ThresholdIndex;
        public string IgnoreBorderText;
        public string BeforePath;
        public string AfterPath;

        public bool SameConditionsAs(CompareConfigSnapshot other)
        {
            if (other == null) return false;
            return Mode == other.Mode
                && AutoAlign == other.AutoAlign
                && UseOcr == other.UseOcr
                && ThresholdIndex == other.ThresholdIndex
                && string.Equals(IgnoreBorderText ?? "0", other.IgnoreBorderText ?? "0", StringComparison.OrdinalIgnoreCase);
        }

        public bool SameFilesAs(CompareConfigSnapshot other)
        {
            if (other == null) return false;
            return string.Equals(BeforePath ?? "", other.BeforePath ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(AfterPath ?? "", other.AfterPath ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class DiffItemInfo
    {
        public int Index { get; set; }
        public string NumberText { get; set; }
        public string Title { get; set; }
        public string Summary { get; set; }
        public string PrimaryLabel { get; set; }
        public bool IsRevision { get; set; }
    }

    public readonly UserControl View;

    private readonly Window owner;
    private readonly ToolTaskContext context;
    private readonly Action<string> launch;
    private readonly string instanceId = Guid.NewGuid().ToString("N").Substring(0, 8);

    private InlineBanner staleBanner;
    private string before;
    private string after;
    private string folder;
    private ProofJob result;
    private CompareConfigSnapshot lastRunConfig;
    private int selectedRegion = -1;
    private bool isZoomedToRegion;
    private string modeBeforeZoom = "diff";
    private double zoomFactor = 1.0;
    private double panOffsetX;
    private double panOffsetY;
    private bool isPanningCanvas;
    private Point panStartPoint;
    private bool panMoved;
    private Int32Rect? currentCropRect;
    private double currentDisplayZoom = 1.0;
    private CancellationTokenSource running;

    // Responsive right panel & overlay drawer state (<760 overlay, >=790 docked restoring user choice)
    private bool rightPanelOpen = true;
    private bool userPreferredDockedOpen = true;
    private bool isNarrowOverlayMode;
    private bool applyingResponsiveLayout;
    private double lastAppliedDrawerWidth = -1;
    private string activeRightTab = "settings";
    private bool settingsDirty;
    private bool syncingUi;
    private bool suppressModeAutoReset;
    private readonly List<DiffItemInfo> currentDiffItems = new List<DiffItemInfo>();

    public event Action StateUpdated;

    public ToolTaskContext TaskContext { get { return context; } }
    public bool Busy { get { return running != null; } }
    public string BeforeFile { get { return before; } }
    public string AfterFile { get { return after; } }
    public ProofJob LastResult { get { return result; } }
    public int SelectedRegionIndex { get { return selectedRegion; } }
    public bool IsZoomedToRegion { get { return isZoomedToRegion; } }
    public double CurrentZoomScale { get { return currentDisplayZoom; } }
    public Int32Rect? CurrentCropRect { get { return currentCropRect; } }
    public bool IsRightPanelOpen { get { return rightPanelOpen; } }
    public bool IsOverlayDrawerMode { get { return isNarrowOverlayMode; } }
    public string ActiveRightTab { get { return activeRightTab; } }
    public bool IsSettingsDirty { get { return settingsDirty; } }
    public bool IsStaleBannerVisible { get { return staleBanner != null && staleBanner.IsBannerVisible; } }
    public string LastStatus { get { var t = Get<TextBlock>("State"); return t == null ? "" : t.Text; } }
    public IList<DiffItemInfo> CurrentDiffItems { get { return currentDiffItems; } }

    public string OutputRoot
    {
        get { return folder; }
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            string next = value.Trim();
            if (string.Equals(folder, next, StringComparison.OrdinalIgnoreCase)) return;
            folder = next;
            UpdateFolderDisplay();
            NotifyStateUpdated();
        }
    }

    public int CompareMode
    {
        get
        {
            var cb = Get<ComboBox>("Sensitivity");
            return cb != null && cb.SelectedIndex >= 0 ? cb.SelectedIndex : 0;
        }
        set
        {
            int idx = Math.Max(0, Math.Min(2, value));
            var cb = Get<ComboBox>("Sensitivity");
            if (cb != null) cb.SelectedIndex = idx;
            var alignCb = Get<CheckBox>("Align");
            if (alignCb != null) alignCb.IsEnabled = idx != 2;
            OnConditionChanged();
        }
    }

    public bool AutoAlign
    {
        get { var cb = Get<CheckBox>("Align"); return cb != null && cb.IsChecked == true; }
        set
        {
            var cb = Get<CheckBox>("Align");
            if (cb != null) cb.IsChecked = value;
            OnConditionChanged();
        }
    }

    public bool UseOcr
    {
        get { var cb = Get<CheckBox>("Ocr"); return cb != null && cb.IsChecked == true; }
        set
        {
            var cb = Get<CheckBox>("Ocr");
            if (cb != null) cb.IsChecked = value;
            OnConditionChanged();
        }
    }

    public int ThresholdModeIndex
    {
        get
        {
            var cb = Get<ComboBox>("ThresholdMode");
            return cb != null && cb.SelectedIndex >= 0 ? cb.SelectedIndex : 0;
        }
        set
        {
            var cb = Get<ComboBox>("ThresholdMode");
            if (cb != null) cb.SelectedIndex = Math.Max(0, Math.Min(3, value));
            OnConditionChanged();
        }
    }

    public double IgnoreBorderMm
    {
        get
        {
            var tb = Get<TextBox>("IgnoreBorder");
            double v;
            if (tb != null && double.TryParse((tb.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v <= 200)
                return v;
            return 0.0;
        }
        set
        {
            var tb = Get<TextBox>("IgnoreBorder");
            if (tb != null) tb.Text = Math.Max(0.0, value).ToString("0.##", CultureInfo.InvariantCulture);
            OnConditionChanged();
        }
    }

    public static string ResolveSampleFile(bool isNew)
    {
        string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例");
        string file = System.IO.Path.Combine(dir, isNew ? "新版.pdf" : "旧版.pdf");
        if (!File.Exists(file))
            throw new FileNotFoundException("未找到内置示例文件：" + file, file);
        return file;
    }

    public T Get<T>(string name) where T : class
    {
        return View != null ? View.FindName(name) as T : null;
    }

    private Button Btn(string key) { return Get<Button>(key); }
    private ListBox Pages { get { return Get<ListBox>("PageList"); } }
    private ListBox DiffListBox { get { return Get<ListBox>("DiffList"); } }
    private ProofResult Current { get { return Pages != null ? Pages.SelectedItem as ProofResult : null; } }

    private void Label(string id, string text)
    {
        var v = Get<TextBlock>(id);
        if (v == null) return;
        v.Text = text ?? "";
        v.ToolTip = string.IsNullOrEmpty(text) ? null : text;
    }

    private void Show(string id, bool visible)
    {
        var el = Get<UIElement>(id);
        if (el != null) el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Click(string id, Action action)
    {
        var b = Btn(id);
        if (b != null) b.Click += delegate { action(); };
    }

    private void NotifyStateUpdated()
    {
        Action h = StateUpdated;
        if (h != null)
        {
            try { h(); }
            catch { }
        }
    }

    private void ShowToastSafe(string msg, ToastLevel level)
    {
        if (context != null && context.HostV2 != null)
        {
            string lvl = level == ToastLevel.Success ? "success"
                : (level == ToastLevel.Warning ? "warning"
                : (level == ToastLevel.Error ? "error" : "info"));
            context.HostV2.ShowToast(msg, lvl);
            return;
        }
        UiFeedback.ShowToast(msg, level, 2600, null, null, owner);
    }

    private static string FormatMiddleEllipsis(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text) || maxChars < 10 || text.Length <= maxChars)
            return text ?? "";
        int keepTail = Math.Max(6, maxChars / 2 - 1);
        int keepHead = Math.Max(4, maxChars - keepTail - 1);
        if (keepHead + keepTail + 1 >= text.Length) return text;
        return text.Substring(0, keepHead) + "…" + text.Substring(text.Length - keepTail);
    }

    private static string FormatShortFolder(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return "输出 / 包装校验";
        try
        {
            string trimmed = fullPath.TrimEnd('\\', '/');
            string leaf = System.IO.Path.GetFileName(trimmed);
            string parent = System.IO.Path.GetDirectoryName(trimmed);
            string parentLeaf = string.IsNullOrEmpty(parent) ? "" : System.IO.Path.GetFileName(parent.TrimEnd('\\', '/'));
            string combined = !string.IsNullOrEmpty(parentLeaf) && !string.IsNullOrEmpty(leaf)
                ? (parentLeaf + " / " + leaf)
                : (string.IsNullOrEmpty(leaf) ? fullPath : leaf);
            return FormatMiddleEllipsis(combined, 26);
        }
        catch
        {
            return FormatMiddleEllipsis(fullPath, 26);
        }
    }

    private void UpdateFolderDisplay()
    {
        Label("Folder", FormatShortFolder(folder));
        var locBtn = Btn("Location");
        if (locBtn != null)
        {
            locBtn.ToolTip = UiFeedback.BuildShortcutTooltip("点击更改输出目录", null, folder);
            AutomationProperties.SetName(locBtn, "输出目录 " + folder);
        }
    }

    private CompareConfigSnapshot CaptureCurrentConfig()
    {
        var tb = Get<TextBox>("IgnoreBorder");
        return new CompareConfigSnapshot
        {
            Mode = CompareMode,
            AutoAlign = AutoAlign,
            UseOcr = UseOcr,
            ThresholdIndex = ThresholdModeIndex,
            IgnoreBorderText = tb != null ? (tb.Text ?? "0").Trim() : "0",
            BeforePath = before ?? "",
            AfterPath = after ?? ""
        };
    }

    private void UpdateStaleBanner()
    {
        var host = Get<Border>("StaleBannerHost");
        if (host == null || staleBanner == null) return;

        if (result == null || lastRunConfig == null)
        {
            settingsDirty = false;
            staleBanner.Hide();
            host.Visibility = Visibility.Collapsed;
            UpdatePrimaryActionPresentation();
            return;
        }

        CompareConfigSnapshot now = CaptureCurrentConfig();
        bool condChanged = !now.SameConditionsAs(lastRunConfig);
        bool fileChanged = !now.SameFilesAs(lastRunConfig);
        settingsDirty = condChanged || fileChanged;

        if (settingsDirty)
        {
            string msg = condChanged
                ? "校验条件已更改　重新校验"
                : "对比文件已更改　重新校验";
            host.Visibility = Visibility.Visible;
            staleBanner.Show(msg, ToastLevel.Warning, "重新校验", async delegate
            {
                if (!Busy && before != null && after != null)
                    await Run();
            }, false);
        }
        else
        {
            staleBanner.Hide();
            host.Visibility = Visibility.Collapsed;
        }

        UpdatePrimaryActionPresentation();
    }

    private void OnConditionChanged()
    {
        if (syncingUi) return;
        UpdateIntroAndGuidanceNotes();
        UpdateStaleBanner();
        NotifyStateUpdated();
    }

    private void UpdateIntroAndGuidanceNotes()
    {
        int mode = CompareMode;
        bool align = AutoAlign;
        Label("IntroNote", mode == 2 || !align
            ? "按页匹配，保持画板原位与实际比例。"
            : "按页匹配，自动校正整体平移和等比缩放。");

        if (result == null)
        {
            string tip = mode == 2
                ? "原始像素模式按原画板左上角比对，保留所有像素差异。"
                : (align
                    ? "整体位移和等比缩放单列，确认印刷尺寸时请核对原画板。"
                    : "按画板左上角对齐，保留位置和缩放差异。");
            var detail = Get<TextBox>("Detail");
            if (detail != null)
                detail.Text = tip + "\n" + ProofJob.Scope + "\nAI 需含 PDF 兼容内容。点击差异框或右侧列表项即可并排放大对照。";
        }
    }

    private void UpdateEmptySlotsVisual()
    {
        bool hasOld = !string.IsNullOrEmpty(before);
        bool hasNew = !string.IsNullOrEmpty(after);

        Label("OldName", hasOld ? FormatMiddleEllipsis(System.IO.Path.GetFileName(before), 18) : "选择旧版");
        Label("NewName", hasNew ? FormatMiddleEllipsis(System.IO.Path.GetFileName(after), 18) : "选择新版");
        var oldTxt = Get<TextBlock>("OldName");
        if (oldTxt != null) oldTxt.ToolTip = before;
        var newTxt = Get<TextBlock>("NewName");
        if (newTxt != null) newTxt.ToolTip = after;

        Label("EmptyOldFileName", hasOld ? FormatMiddleEllipsis(System.IO.Path.GetFileName(before), 24) : "点击或拖入 PDF / AI");
        Label("EmptyNewFileName", hasNew ? FormatMiddleEllipsis(System.IO.Path.GetFileName(after), 24) : "点击或拖入 PDF / AI");

        var oldCard = Get<Border>("EmptyOldCard");
        var newCard = Get<Border>("EmptyNewCard");
        if (oldCard != null)
            oldCard.SetResourceReference(Border.BackgroundProperty, hasOld ? "SelectedBg" : "InputBg");
        if (newCard != null)
            newCard.SetResourceReference(Border.BackgroundProperty, hasNew ? "SelectedBg" : "InputBg");

        var guide = Get<TextBlock>("EmptyGuidanceText");
        if (guide != null)
        {
            if (hasOld && !hasNew)
            {
                guide.Text = "已选择旧版，请补充新版文件后再开始校验";
                guide.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
            else if (!hasOld && hasNew)
            {
                guide.Text = "已选择新版，请补充旧版文件后再开始校验";
                guide.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
            else if (hasOld && hasNew && string.Equals(before, after, StringComparison.OrdinalIgnoreCase))
            {
                guide.Text = "旧版与新版指向同一份文件，请核对版本顺序";
                guide.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            }
            else if (hasOld && hasNew)
            {
                guide.Text = "新旧两版已就绪，核对右侧校验设置后点击「开始校验」";
                guide.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
            else
            {
                guide.Text = "支持 PDF 与带 PDF 兼容内容的 AI 稿件";
                guide.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            }
        }

        // Show compact top-left file bar whenever at least one file is loaded (hidden on very narrow widths)
        double paneW = View != null ? View.ActualWidth : 0;
        Show("CompactFileBar", (hasOld || hasNew) && (paneW <= 0 || paneW >= 620));
    }

    private void UpdatePrimaryActionPresentation()
    {
        var runBtn = Btn("Run");
        var reportBtn = Btn("Report");
        var rerunBtn = Btn("ReRunSecondaryBtn");
        var openBtn = Btn("Open");
        var narrowCta = Btn("NarrowPrimaryCtaBtn");

        bool hasResult = result != null && !string.IsNullOrEmpty(result.Report);
        bool readyToRun = !string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(after);

        if (Busy)
        {
            SetRunButtonVisual(true);
            if (runBtn != null)
            {
                runBtn.Visibility = Visibility.Visible;
                runBtn.IsEnabled = true;
            }
            if (reportBtn != null) reportBtn.Visibility = Visibility.Collapsed;
            if (rerunBtn != null) rerunBtn.Visibility = Visibility.Collapsed;
            if (openBtn != null) openBtn.Visibility = Visibility.Collapsed;

            if (narrowCta != null)
            {
                narrowCta.Content = "停止";
                narrowCta.IsEnabled = true;
            }
        }
        else if (hasResult)
        {
            // Post-run: prominent white pill CTA is "查看报告" (matching 05-包装校验.png), marking stale report as previous result!
            if (runBtn != null)
            {
                runBtn.Visibility = settingsDirty ? Visibility.Visible : Visibility.Collapsed;
                runBtn.IsEnabled = readyToRun;
                SetRunButtonVisual(false);
            }
            if (reportBtn != null)
            {
                reportBtn.Visibility = Visibility.Visible;
                reportBtn.IsEnabled = true;
                reportBtn.Content = settingsDirty ? "查看上次报告" : "查看报告";
                Style reportStyle = UiTheme.StyleOf(settingsDirty ? "SecondaryButtonLarge" : "PrimaryButton");
                if (reportStyle != null) reportBtn.Style = reportStyle;
                reportBtn.Margin = settingsDirty ? new Thickness(0, 8, 0, 0) : new Thickness(0);
            }
            if (rerunBtn != null)
            {
                rerunBtn.Visibility = settingsDirty ? Visibility.Collapsed : Visibility.Visible;
                rerunBtn.IsEnabled = readyToRun;
            }
            if (openBtn != null)
            {
                openBtn.Visibility = Visibility.Visible;
                openBtn.IsEnabled = !string.IsNullOrEmpty(result.Folder);
            }
            if (narrowCta != null)
            {
                narrowCta.Content = settingsDirty ? "重新校验" : "查看报告";
                narrowCta.IsEnabled = true;
            }
        }
        else
        {
            SetRunButtonVisual(false);
            if (runBtn != null)
            {
                runBtn.Visibility = Visibility.Visible;
                runBtn.IsEnabled = readyToRun;
            }
            if (reportBtn != null)
            {
                reportBtn.Visibility = Visibility.Collapsed;
                reportBtn.IsEnabled = false;
            }
            if (rerunBtn != null) rerunBtn.Visibility = Visibility.Collapsed;
            if (openBtn != null)
            {
                openBtn.Visibility = Visibility.Collapsed;
                openBtn.IsEnabled = false;
            }
            if (narrowCta != null)
            {
                narrowCta.Content = "开始校验";
                narrowCta.IsEnabled = readyToRun;
            }
        }

        if (narrowCta != null)
            narrowCta.Visibility = !rightPanelOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    public ProofPanel(Window w, string root, Action<string> open)
        : this(w, root, open, null)
    {
    }

    public ProofPanel(ToolTaskContext taskContext)
        : this(
            taskContext != null && taskContext.Host != null ? taskContext.Host.OwnerWindow : null,
            taskContext != null ? taskContext.OutputRoot : System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出"),
            taskContext != null && taskContext.Host != null
                ? new Action<string>(delegate(string p) { taskContext.Host.OpenPath(p); })
                : new Action<string>(DefaultOpenPath),
            taskContext)
    {
    }

    private static void DefaultOpenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { }
    }

    private ProofPanel(Window w, string root, Action<string> open, ToolTaskContext taskContext)
    {
        owner = w;
        context = taskContext;
        launch = open ?? DefaultOpenPath;
        UiTheme.EnsureLoaded();

        string baseOut = string.IsNullOrWhiteSpace(root)
            ? System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出")
            : root;
        folder = System.IO.Path.Combine(baseOut, "包装校验");

        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("proof.xaml"))
            View = (UserControl)XamlReader.Load(stream);

        InitializeChromeAndEvents();

        if (context != null)
        {
            Dictionary<string, object> defaults = (context.DefaultsSnapshot != null && context.DefaultsSnapshot.Count > 0)
                ? context.DefaultsSnapshot
                : SettingsStore.GetFactoryPluginDefaults("proof");
            ApplyDefaultsDictionary(defaults);
        }

        Reset();

        if (context != null && context.InitialPrefill != null)
        {
            ApplyPrefill(context.InitialPrefill);
        }
    }

    private void InitializeChromeAndEvents()
    {
        // Unique per-instance GroupNames so multiple Proof tabs in split-screen NEVER steal checked state!
        string modeGroup = "ProofMode_" + instanceId;
        foreach (string id in new[] { "Diff", "Pair", "Old", "New" })
        {
            var rb = Get<RadioButton>(id);
            if (rb != null)
            {
                rb.GroupName = modeGroup;
                rb.Checked += delegate
                {
                    if (!suppressModeAutoReset)
                    {
                        if (Get<RadioButton>("Pair").IsChecked != true && isZoomedToRegion)
                        {
                            // User switched to Diff/Old/New -> show whole page while keeping selectedRegion highlighted!
                            isZoomedToRegion = false;
                            panOffsetX = 0;
                            panOffsetY = 0;
                        }
                        Paint();
                    }
                };
            }
        }

        string rightTabGroup = "ProofRightTab_" + instanceId;
        var tabDiffs = Get<RadioButton>("TabDiffList");
        var tabSettings = Get<RadioButton>("TabSettings");
        if (tabDiffs != null)
        {
            tabDiffs.GroupName = rightTabGroup;
            tabDiffs.Checked += delegate { SetActiveRightTab("diffs"); };
        }
        if (tabSettings != null)
        {
            tabSettings.GroupName = rightTabGroup;
            tabSettings.Checked += delegate { SetActiveRightTab("settings"); };
        }

        // Attach 120ms physical segmented slider on top view switch (Right panel uses clean UnderlineTabItem!)
        UiMotion.AttachSegmentedSlider(Get<Border>("ModesTrack"), Get<Panel>("Modes"));

        // Configure unified 24x24 monochrome stroke icons
        var toggleIcon = Get<ContentControl>("ToggleRightPanelIcon");
        if (toggleIcon != null) toggleIcon.Content = UiTheme.BuildStrokeIcon("IconGeoPanelRight", 14, "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("CloseDrawerBtn"), "IconGeoClose", 12, "收起右侧面板", "Esc", "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("Swap"), "IconGeoSwap", 14, "互换旧版与新版文件", null, "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("EmptySwapBtn"), "IconGeoSwap", 16, "互换旧版与新版文件", null, "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("Prev"), "IconGeoChevronLeft", 13, "上一处差异", "←", "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("Next"), "IconGeoChevronRight", 13, "下一处差异", "→", "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("ZoomOutBtn"), "IconGeoMinus", 13, "缩小视图", null, "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("ZoomInBtn"), "IconGeoPlus", 13, "放大视图", null, "IconDefaultBrush");
        UiTheme.ConfigureIconButton(Btn("Whole"), "IconGeoFitCanvas", 14, "整页适应", "Esc", "IconDefaultBrush");

        var oldIcon = Get<ContentControl>("EmptyOldIcon");
        if (oldIcon != null) oldIcon.Content = UiTheme.BuildStrokeIcon("IconGeoDocument", 24, "IconDefaultBrush");
        var newIcon = Get<ContentControl>("EmptyNewIcon");
        if (newIcon != null) newIcon.Content = UiTheme.BuildStrokeIcon("IconGeoDocument", 24, "IconDefaultBrush");
        var locIcon = Get<ContentControl>("LocationIcon");
        if (locIcon != null) locIcon.Content = UiTheme.BuildStrokeIcon("IconGeoFolder", 14, "IconDefaultBrush");

        SetRunButtonVisual(false);

        // Stale condition non-blocking inline banner
        staleBanner = UiFeedback.CreateBanner();
        var staleHost = Get<Border>("StaleBannerHost");
        if (staleHost != null) staleHost.Child = staleBanner;

        // Empty-state two-slot file cards + sample button
        var oldCard = Get<Border>("EmptyOldCard");
        if (oldCard != null)
        {
            oldCard.MouseLeftButtonDown += delegate { if (!Busy) Pick(true); };
            oldCard.MouseEnter += delegate { if (string.IsNullOrEmpty(before)) oldCard.SetResourceReference(Border.BackgroundProperty, "HoverBg"); };
            oldCard.MouseLeave += delegate { oldCard.SetResourceReference(Border.BackgroundProperty, !string.IsNullOrEmpty(before) ? "SelectedBg" : "InputBg"); };
        }
        var newCard = Get<Border>("EmptyNewCard");
        if (newCard != null)
        {
            newCard.MouseLeftButtonDown += delegate { if (!Busy) Pick(false); };
            newCard.MouseEnter += delegate { if (string.IsNullOrEmpty(after)) newCard.SetResourceReference(Border.BackgroundProperty, "HoverBg"); };
            newCard.MouseLeave += delegate { newCard.SetResourceReference(Border.BackgroundProperty, !string.IsNullOrEmpty(after) ? "SelectedBg" : "InputBg"); };
        }
        Click("EmptySwapBtn", delegate { if (!Busy) Set(after, before); });
        Click("UseSampleBtn", delegate
        {
            if (Busy) return;
            try { Set("sample", "sample"); }
            catch (Exception ex) { ShowToastSafe(ex.Message, ToastLevel.Warning); }
        });

        // Wire buttons
        Click("ToggleRightPanelBtn", delegate { ToggleRightPanel(null, true); });
        Click("CloseDrawerBtn", delegate { ToggleRightPanel(false, true); });
        var backdrop = Get<Border>("DrawerBackdrop");
        if (backdrop != null)
            backdrop.MouseLeftButtonDown += delegate { ToggleRightPanel(false, true); };

        Click("Before", delegate { if (!Busy) Pick(true); });
        Click("After", delegate { if (!Busy) Pick(false); });
        Click("Swap", delegate { if (!Busy) Set(after, before); });
        Click("Location", delegate
        {
            if (Busy) return;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "选择包装校验输出目录", SelectedPath = Directory.Exists(folder) ? folder : AppDomain.CurrentDomain.BaseDirectory })
            {
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    folder = dlg.SelectedPath;
                    UpdateFolderDisplay();
                    NotifyStateUpdated();
                }
            }
        });
        Click("Open", delegate { if (result != null && !string.IsNullOrEmpty(result.Folder)) launch(result.Folder); });
        Click("Report", delegate { if (result != null && !string.IsNullOrEmpty(result.Report)) launch(result.Report); });
        Click("SaveDefaultsBtn", SaveCurrentAsDefaults);
        Click("ResetSettingsBtn", ResetSettingsToFactory);

        var runBtn = Btn("Run");
        if (runBtn != null)
        {
            runBtn.Click += async delegate
            {
                if (Busy) Stop();
                else await Run();
            };
        }
        var rerunBtn = Btn("ReRunSecondaryBtn");
        if (rerunBtn != null)
        {
            rerunBtn.Click += async delegate
            {
                if (!Busy && before != null && after != null) await Run();
            };
        }
        var narrowCta = Btn("NarrowPrimaryCtaBtn");
        if (narrowCta != null)
        {
            narrowCta.Click += async delegate
            {
                if (Busy) Stop();
                else if (result != null && !settingsDirty && !string.IsNullOrEmpty(result.Report)) launch(result.Report);
                else if (before != null && after != null) await Run();
            };
        }

        // Settings controls trigger stale banner when a result already exists (non-blocking!)
        foreach (string id in new[] { "Align", "Ocr" })
        {
            var cb = Get<CheckBox>(id);
            if (cb != null) cb.Click += delegate { OnConditionChanged(); };
        }
        var sens = Get<ComboBox>("Sensitivity");
        if (sens != null)
        {
            sens.SelectionChanged += delegate
            {
                var alignCb = Get<CheckBox>("Align");
                if (alignCb != null) alignCb.IsEnabled = sens.SelectedIndex != 2;
                OnConditionChanged();
            };
        }
        var thresh = Get<ComboBox>("ThresholdMode");
        if (thresh != null) thresh.SelectionChanged += delegate { OnConditionChanged(); };
        var ignoreBox = Get<TextBox>("IgnoreBorder");
        if (ignoreBox != null) ignoreBox.TextChanged += delegate { OnConditionChanged(); };

        // Page selection & diff list synchronization
        Pages.SelectionChanged += delegate
        {
            if (syncingUi) return;
            selectedRegion = -1;
            isZoomedToRegion = false;
            zoomFactor = 1.0;
            panOffsetX = 0;
            panOffsetY = 0;
            SyncPagePillSelection();
            RebuildDiffList();
            Paint();
        };

        DiffListBox.SelectionChanged += delegate
        {
            if (syncingUi) return;
            int idx = DiffListBox.SelectedIndex;
            if (idx >= 0 && Current != null && Current.Boxes != null && idx < Current.Boxes.Count)
            {
                FocusRegion(idx, true);
                if (isNarrowOverlayMode && rightPanelOpen)
                    ToggleRightPanel(false, false);
            }
        };

        Click("Prev", delegate { MoveBox(-1); });
        Click("Next", delegate { MoveBox(1); });
        Click("Whole", delegate { ReturnToWholePage(true); });
        Click("ZoomInBtn", delegate { AdjustZoom(1.3); });
        Click("ZoomOutBtn", delegate { AdjustZoom(1.0 / 1.3); });

        // Drag & drop PDF / AI
        View.PreviewDragOver += delegate(object s, DragEventArgs e)
        {
            e.Effects = !Busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        View.PreviewDrop += delegate(object s, DragEventArgs e)
        {
            e.Handled = true;
            if (Busy || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files.Length < 1 || files.Length > 2 || files.Any(f => !File.Exists(f) || !new[] { ".pdf", ".ai" }.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
            {
                Label("State", "请拖入 1–2 份 PDF / AI 文件");
                ShowToastSafe("包装校验仅支持拖入 1–2 份 PDF / AI 文件", ToastLevel.Warning);
                return;
            }
            if (files.Length == 2)
            {
                Set(files[0], files[1]);
                return;
            }

            // Route 1 dropped file to whichever slot was hit (Old slot / New slot / fallback)
            bool hitNew = IsHitOnElement(Get<UIElement>("EmptyNewCard"), e) || IsHitOnElement(Btn("After"), e);
            bool hitOld = IsHitOnElement(Get<UIElement>("EmptyOldCard"), e) || IsHitOnElement(Btn("Before"), e);
            if (hitOld && !hitNew) Set(files[0], after);
            else if (hitNew && !hitOld) Set(before, files[0]);
            else if (string.IsNullOrEmpty(before)) Set(files[0], after);
            else Set(before, files[0]);
        };

        // Click, zoom, and synced drag-pan on comparison canvas
        WireCanvasImageEvents(Get<Image>("Left"), true);
        WireCanvasImageEvents(Get<Image>("Right"), false);

        var leftHost = Get<Grid>("LeftImageHost");
        if (leftHost != null) leftHost.SizeChanged += delegate { RedrawOverlays(); };
        var rightHost = Get<Grid>("RightImageHost");
        if (rightHost != null) rightHost.SizeChanged += delegate { RedrawOverlays(); };

        // Keyboard navigation: ←/→ step diffs ONLY in canvas context (NOT inside TextBox/ComboBox/ListBox/Settings!);
        // Esc closes overlay drawer first or returns to whole page preserving selection.
        View.PreviewKeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (isNarrowOverlayMode && rightPanelOpen)
                {
                    ToggleRightPanel(false, true);
                    e.Handled = true;
                    return;
                }
                if (Current != null && !Busy && isZoomedToRegion)
                {
                    ReturnToWholePage(true);
                    e.Handled = true;
                    return;
                }
            }

            if (Current == null || Busy) return;
            if (!IsCanvasKeyboardContext()) return;

            if (e.Key == Key.Right || e.Key == Key.Left)
            {
                MoveBox(e.Key == Key.Right ? 1 : -1);
                e.Handled = true;
            }
        };

        // Responsive layout measured on THIS pane's own width (<760 overlay drawer, >=790 docked, <490 compact)
        // Guard against re-entrancy and only react when size actually changed significantly!
        View.SizeChanged += delegate(object s, SizeChangedEventArgs e)
        {
            if (applyingResponsiveLayout) return;
            ApplyResponsiveLayout(e.NewSize.Width, e.NewSize.Height);
        };
    }

    private static bool IsHitOnElement(UIElement el, DragEventArgs e)
    {
        if (el == null || !el.IsVisible) return false;
        try
        {
            Point pt = e.GetPosition(el);
            return el.InputHitTest(pt) != null;
        }
        catch { return false; }
    }

    private bool IsCanvasKeyboardContext()
    {
        DependencyObject focused = Keyboard.FocusedElement as DependencyObject;
        if (focused == null) return true;

        // Reject arrow stepping when focus is inside right panel or any text/combo/list/slider input control!
        var rightPanel = Get<Border>("RightPanel");
        var cur = focused;
        while (cur != null)
        {
            if (cur == rightPanel) return false;
            if (cur is TextBoxBase || cur is ComboBox || cur is ComboBoxItem || cur is ListBox || cur is ListBoxItem || cur is Slider)
                return false;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return true;
    }

    private void WireCanvasImageEvents(Image img, bool isLeft)
    {
        if (img == null) return;

        img.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
        {
            FocusCanvasArea();
            if (isZoomedToRegion && Current != null)
            {
                isPanningCanvas = true;
                panMoved = false;
                panStartPoint = e.GetPosition(img);
                img.CaptureMouse();
                e.Handled = true;
                return;
            }
            if (Current != null && Current.Boxes != null && Current.Boxes.Count > 0)
            {
                InspectFromImage(img, e.GetPosition(img));
                e.Handled = true;
            }
        };

        img.MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (!isPanningCanvas || !isZoomedToRegion || Current == null || !currentCropRect.HasValue) return;
            Point now = e.GetPosition(img);
            double dx = now.X - panStartPoint.X;
            double dy = now.Y - panStartPoint.Y;
            if (!panMoved && Math.Abs(dx) + Math.Abs(dy) < 4.0) return;

            panMoved = true;
            panStartPoint = now;

            if (img.ActualWidth > 1 && img.ActualHeight > 1)
            {
                double scaleX = currentCropRect.Value.Width / img.ActualWidth;
                double scaleY = currentCropRect.Value.Height / img.ActualHeight;
                panOffsetX -= dx * scaleX;
                panOffsetY -= dy * scaleY;
                Paint();
            }
        };

        img.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
        {
            if (!isPanningCanvas) return;
            bool wasMoved = panMoved;
            isPanningCanvas = false;
            panMoved = false;
            if (img.IsMouseCaptured) img.ReleaseMouseCapture();

            // Pure click (without drag-pan) while zoomed returns to whole page preserving selection
            if (!wasMoved && isZoomedToRegion)
            {
                ReturnToWholePage(true);
            }
        };

        img.MouseWheel += OnCanvasMouseWheel;
        img.SizeChanged += delegate { RedrawOverlays(); };
    }

    private void FocusCanvasArea()
    {
        var canvas = Get<Grid>("CanvasArea");
        if (canvas != null)
        {
            try { canvas.Focus(); }
            catch { }
        }
    }

    private void ApplyResponsiveLayout(double width, double height)
    {
        if (width <= 0 || applyingResponsiveLayout) return;
        applyingResponsiveLayout = true;
        try
        {
            // Hysteresis breakpoints per Section 04: <760 overlay drawer, >=790 restore docked user choice
            if (width < DrawerCollapseBreakpoint && !isNarrowOverlayMode)
            {
                isNarrowOverlayMode = true;
                rightPanelOpen = false;
                ApplyRightPanelPlacement(false);
            }
            else if (width >= DrawerRestoreBreakpoint && isNarrowOverlayMode)
            {
                isNarrowOverlayMode = false;
                rightPanelOpen = userPreferredDockedOpen;
                ApplyRightPanelPlacement(false);
            }
            else if (isNarrowOverlayMode && rightPanelOpen)
            {
                double nextDrawerW = Math.Max(220, Math.Min(RightPanelExpandedWidth, width - 24));
                if (Math.Abs(nextDrawerW - lastAppliedDrawerWidth) > 1.0)
                    ApplyRightPanelPlacement(false);
            }

            bool veryCompact = width < 490;
            bool hasFiles = !string.IsNullOrEmpty(before) || !string.IsNullOrEmpty(after);
            Show("CompactFileBar", hasFiles && width >= 620);

            var sizeBlock = Get<TextBlock>("Size");
            if (sizeBlock != null)
                sizeBlock.Visibility = veryCompact ? Visibility.Collapsed : Visibility.Visible;

            // Short height (<420): collapse detail card so DiffList stays usable
            var detailCard = Get<Border>("DetailCard");
            var detailBox = Get<TextBox>("Detail");
            if (detailCard != null && detailBox != null)
            {
                bool hasNotes = result != null && !string.IsNullOrWhiteSpace(detailBox.Text);
                if (!hasNotes || height < 420)
                {
                    detailCard.Visibility = Visibility.Collapsed;
                }
                else if (height < 520)
                {
                    detailCard.Visibility = Visibility.Visible;
                    detailBox.MinHeight = 30;
                    detailBox.MaxHeight = 48;
                }
                else
                {
                    detailCard.Visibility = Visibility.Visible;
                    detailBox.MinHeight = 38;
                    detailBox.MaxHeight = 88;
                }
            }

            UpdatePrimaryActionPresentation();
        }
        finally
        {
            applyingResponsiveLayout = false;
        }
    }

    private void ApplyRightPanelPlacement()
    {
        ApplyRightPanelPlacement(true);
    }

    private void ApplyRightPanelPlacement(bool animateDrawer)
    {
        var panel = Get<Border>("RightPanel");
        var col = Get<ColumnDefinition>("RightPanelCol");
        var backdrop = Get<Border>("DrawerBackdrop");
        var toggleBtn = Btn("ToggleRightPanelBtn");
        var closeDrawerBtn = Btn("CloseDrawerBtn");
        if (panel == null || col == null) return;

        if (isNarrowOverlayMode)
        {
            // Collapse docked column completely; render panel as an overlay drawer bounded to pane width - 24!
            col.Width = new GridLength(0);
            double paneW = View != null && View.ActualWidth > 48 ? View.ActualWidth : 400;
            double drawerW = Math.Max(220, Math.Min(RightPanelExpandedWidth, paneW - 24));
            lastAppliedDrawerWidth = drawerW;

            Grid.SetColumn(panel, 0);
            Grid.SetColumnSpan(panel, 2);
            Panel.SetZIndex(panel, 20);
            panel.HorizontalAlignment = HorizontalAlignment.Right;
            panel.Width = drawerW;
            panel.CornerRadius = new CornerRadius(16, 0, 0, 16);
            panel.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
            panel.Visibility = rightPanelOpen ? Visibility.Visible : Visibility.Collapsed;

            if (backdrop != null)
                backdrop.Visibility = rightPanelOpen ? Visibility.Visible : Visibility.Collapsed;
            if (toggleBtn != null)
            {
                toggleBtn.Visibility = Visibility.Visible;
                toggleBtn.Tag = rightPanelOpen ? "Active" : null;
            }
            if (closeDrawerBtn != null)
                closeDrawerBtn.Visibility = Visibility.Visible;

            if (animateDrawer && rightPanelOpen)
                UiMotion.AnimateDrawerSlideIn(panel, 20, UiMotion.PanelCollapseMs);
        }
        else
        {
            // Normal wide mode: docked right column 304 DIP
            lastAppliedDrawerWidth = -1;
            Grid.SetColumn(panel, 1);
            Grid.SetColumnSpan(panel, 1);
            Panel.SetZIndex(panel, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Width = double.NaN;
            panel.CornerRadius = new CornerRadius(0);
            panel.SetResourceReference(Border.BackgroundProperty, "DrawerSurfaceBg");

            if (backdrop != null) backdrop.Visibility = Visibility.Collapsed;
            if (closeDrawerBtn != null) closeDrawerBtn.Visibility = Visibility.Collapsed;
            if (toggleBtn != null)
            {
                toggleBtn.Visibility = rightPanelOpen ? Visibility.Collapsed : Visibility.Visible;
                toggleBtn.Tag = rightPanelOpen ? "Active" : null;
            }

            if (rightPanelOpen)
            {
                panel.Visibility = Visibility.Visible;
                col.Width = new GridLength(RightPanelExpandedWidth);
            }
            else
            {
                panel.Visibility = Visibility.Collapsed;
                col.Width = new GridLength(0);
            }
        }

        UpdatePrimaryActionPresentation();
        View.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RedrawOverlays));
    }

    private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Current == null) return;
        AdjustZoom(e.Delta > 0 ? 1.2 : (1.0 / 1.2));
        e.Handled = true;
    }

    private void AdjustZoom(double factor)
    {
        if (Current == null) return;
        if (!isZoomedToRegion)
        {
            if (Current.Boxes != null && Current.Boxes.Count > 0)
            {
                int idx = selectedRegion >= 0 && selectedRegion < Current.Boxes.Count ? selectedRegion : 0;
                FocusRegion(idx, false);
                if (Math.Abs(factor - 1.0) > 0.01)
                {
                    zoomFactor = Math.Max(0.5, Math.Min(3.5, zoomFactor * factor));
                    Paint();
                }
            }
            return;
        }
        zoomFactor = Math.Max(0.5, Math.Min(3.5, zoomFactor * factor));
        Paint();
    }

    public void SetActiveRightTab(string tabKey)
    {
        string norm = string.Equals(tabKey, "settings", StringComparison.OrdinalIgnoreCase) ? "settings" : "diffs";
        activeRightTab = norm;

        var td = Get<RadioButton>("TabDiffList");
        var ts = Get<RadioButton>("TabSettings");
        if (td != null && td.IsChecked != (norm == "diffs")) td.IsChecked = (norm == "diffs");
        if (ts != null && ts.IsChecked != (norm == "settings")) ts.IsChecked = (norm == "settings");

        var pd = Get<UIElement>("PanelDiffList");
        var ps = Get<UIElement>("PanelSettings");
        if (pd != null) pd.Visibility = norm == "diffs" ? Visibility.Visible : Visibility.Collapsed;
        if (ps != null) ps.Visibility = norm == "settings" ? Visibility.Visible : Visibility.Collapsed;

        UIElement active = norm == "diffs" ? pd : ps;
        if (active != null) UiMotion.FadeIn(active, UiMotion.ToggleTabMs, 0.55, null);
        NotifyStateUpdated();
    }

    public void ToggleRightPanel(bool? expand, bool userInitiated)
    {
        bool next = expand.HasValue ? expand.Value : !rightPanelOpen;
        if (userInitiated && !isNarrowOverlayMode)
            userPreferredDockedOpen = next;
        if (next == rightPanelOpen) return;
        rightPanelOpen = next;
        ApplyRightPanelPlacement();
        NotifyStateUpdated();
    }

    private void Pick(bool first)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "包装设计稿 (*.pdf, *.ai)|*.pdf;*.ai",
            Title = first ? "选择旧版 PDF / AI" : "选择新版 PDF / AI"
        };
        if (dlg.ShowDialog(owner) == true)
            Set(first ? dlg.FileName : before, first ? after : dlg.FileName);
    }

    public void Set(string oldFile, string newFile)
    {
        if (string.Equals(oldFile, "sample", StringComparison.OrdinalIgnoreCase)) oldFile = ResolveSampleFile(false);
        if (string.Equals(newFile, "sample", StringComparison.OrdinalIgnoreCase)) newFile = ResolveSampleFile(true);
        before = oldFile;
        after = newFile;
        UpdateEmptySlotsVisual();

        if (result != null && before != null && after != null)
        {
            Label("State", string.Equals(before, after, StringComparison.OrdinalIgnoreCase)
                ? "注意：旧版与新版为同一份文件"
                : "文件已变更，请重新校验");
            UpdateStaleBanner();
            UpdatePrimaryActionPresentation();
            NotifyStateUpdated();
        }
        else
        {
            Reset();
        }
    }

    private void Reset()
    {
        result = null;
        lastRunConfig = null;
        settingsDirty = false;
        selectedRegion = -1;
        isZoomedToRegion = false;
        zoomFactor = 1.0;
        panOffsetX = 0;
        panOffsetY = 0;
        currentCropRect = null;
        currentDiffItems.Clear();

        syncingUi = true;
        try
        {
            Pages.ItemsSource = null;
            DiffListBox.ItemsSource = null;
            var pills = Get<WrapPanel>("PagePillsWrap");
            if (pills != null) pills.Children.Clear();
        }
        finally { syncingUi = false; }

        Show("DiffEmptyHint", true);
        Show("DiffListHeaderRow", false);
        Show("DetailCard", false);
        Label("DiffCountLabel", "0 处");
        Label("Overview", "");
        Label("PageTitle", "差异区域");
        UpdateEmptySlotsVisual();
        UpdateFolderDisplay();
        UpdateIntroAndGuidanceNotes();
        UpdateStaleBanner();

        // Section 04: pre-run shows 校验设置 tab by default!
        SetActiveRightTab("settings");
        Paint();

        bool ready = before != null && after != null;
        Label("State", !ready
            ? (before != null || after != null ? "请补齐另一版文件" : "请选择旧版与新版文件")
            : string.Equals(before, after, StringComparison.OrdinalIgnoreCase)
                ? "注意：旧版与新版为同一份文件"
                : "准备就绪，可开始校验");
        UpdatePrimaryActionPresentation();
        NotifyStateUpdated();
    }

    public Dictionary<string, object> CaptureDefaultsDictionary()
    {
        var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        d["mode"] = CompareMode;
        d["autoAlign"] = AutoAlign;
        d["useOcr"] = UseOcr;
        d["defaultView"] = GetCurrentViewModeKey();
        return d;
    }

    public void ApplyDefaultsDictionary(Dictionary<string, object> defaults)
    {
        if (defaults == null || defaults.Count == 0) return;
        syncingUi = true;
        try
        {
            object raw;
            int iv;
            bool bv;
            if (TryGet(defaults, "mode", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
            {
                int idx = Math.Max(0, Math.Min(2, iv));
                var sens = Get<ComboBox>("Sensitivity");
                if (sens != null) sens.SelectedIndex = idx;
                var alignCb = Get<CheckBox>("Align");
                if (alignCb != null) alignCb.IsEnabled = idx != 2;
            }
            if (TryGet(defaults, "autoAlign", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
            {
                var alignCb = Get<CheckBox>("Align");
                if (alignCb != null) alignCb.IsChecked = bv;
            }
            if (TryGet(defaults, "useOcr", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
            {
                var ocrCb = Get<CheckBox>("Ocr");
                if (ocrCb != null) ocrCb.IsChecked = bv;
            }
            if (TryGet(defaults, "defaultView", out raw) && raw != null)
            {
                SetViewModeRadio(Convert.ToString(raw, CultureInfo.InvariantCulture));
            }
        }
        finally { syncingUi = false; }
        UpdateIntroAndGuidanceNotes();
        UpdateStaleBanner();
    }

    private static bool TryGet(Dictionary<string, object> dict, string key, out object value)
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

    private void SaveCurrentAsDefaults()
    {
        Dictionary<string, object> captured = CaptureDefaultsDictionary();
        SettingsValidationResult valRes = null;
        if (context != null && context.HostV2 != null)
        {
            valRes = context.HostV2.SavePluginDefaults("proof", captured);
        }
        else
        {
            SettingsStore store = context != null && context.Settings != null ? context.Settings : SettingsStore.Load();
            store.TryUpdatePluginDefaults("proof", captured, null, out valRes, true);
        }

        if (valRes != null && !valRes.IsValid)
        {
            ShowToastSafe("保存默认值失败：" + valRes.FirstError, ToastLevel.Error);
            return;
        }
        ShowToastSafe("已将当前校验设置设为默认值（仅影响新建任务）", ToastLevel.Success);
    }

    private void ResetSettingsToFactory()
    {
        ApplyDefaultsDictionary(SettingsStore.GetFactoryPluginDefaults("proof"));
        syncingUi = true;
        try
        {
            var tm = Get<ComboBox>("ThresholdMode");
            if (tm != null) tm.SelectedIndex = 0;
            var ib = Get<TextBox>("IgnoreBorder");
            if (ib != null) ib.Text = "0";
        }
        finally { syncingUi = false; }
        OnConditionChanged();
        ShowToastSafe("已恢复包装校验默认设置", ToastLevel.Info);
    }

    public ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
    {
        if (payload == null) return ToolPrefillResult.Ok("");
        if (Busy) return ToolPrefillResult.NeedsInput("", null, "包装校验正在运行中。");

        string nextOld = before;
        string nextNew = after;
        bool filesUpdated = false;

        if (payload.AttachedFiles != null && payload.AttachedFiles.Length > 0)
        {
            if (payload.AttachedFiles.Length >= 2)
            {
                nextOld = payload.AttachedFiles[0];
                nextNew = payload.AttachedFiles[1];
                filesUpdated = true;
            }
            else if (payload.AttachedFiles.Length == 1)
            {
                if (string.IsNullOrEmpty(nextOld)) nextOld = payload.AttachedFiles[0];
                else nextNew = payload.AttachedFiles[0];
                filesUpdated = true;
            }
        }

        if (payload.Parameters != null)
        {
            object raw;
            if (TryGet(payload.Parameters, "oldFile", out raw) || TryGet(payload.Parameters, "before", out raw))
            {
                nextOld = raw == null ? null : Convert.ToString(raw, CultureInfo.InvariantCulture);
                filesUpdated = true;
            }
            if (TryGet(payload.Parameters, "newFile", out raw) || TryGet(payload.Parameters, "after", out raw))
            {
                nextNew = raw == null ? null : Convert.ToString(raw, CultureInfo.InvariantCulture);
                filesUpdated = true;
            }
            if (TryGet(payload.Parameters, "outputRoot", out raw) || TryGet(payload.Parameters, "outputDir", out raw))
            {
                string outStr = raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(outStr)) OutputRoot = outStr;
            }
            if (TryGet(payload.Parameters, "mode", out raw) && raw != null)
            {
                string m = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
                if (m == "fine" || m == "strict" || m == "1" || m == "精细") CompareMode = 1;
                else if (m == "raw" || m == "2" || m == "原始") CompareMode = 2;
                else CompareMode = 0;
            }
            bool bv;
            if ((TryGet(payload.Parameters, "autoAlign", out raw) || TryGet(payload.Parameters, "align", out raw)) && OutputPathGuard.TryConvertBool(raw, out bv))
                AutoAlign = bv;
            if ((TryGet(payload.Parameters, "useOcr", out raw) || TryGet(payload.Parameters, "ocr", out raw)) && OutputPathGuard.TryConvertBool(raw, out bv))
                UseOcr = bv;
        }

        if (filesUpdated)
        {
            try { Set(nextOld, nextNew); }
            catch (Exception ex) { return ToolPrefillResult.NeedsInput("oldFile", new[] { "oldFile", "newFile" }, ex.Message); }
        }

        if (string.IsNullOrEmpty(before) || string.IsNullOrEmpty(after))
        {
            List<string> missing = new List<string>();
            if (string.IsNullOrEmpty(before)) missing.Add("oldFile");
            if (string.IsNullOrEmpty(after)) missing.Add("newFile");
            return ToolPrefillResult.NeedsInput(missing[0], missing, "请先选择旧版和新版 PDF / AI 文件后再开始校验。");
        }

        return ToolPrefillResult.Ok("已载入对比文件与参数，可开始校验。");
    }

    public Dictionary<string, object> GetResultSnapshot() { return GetResultSnapshot(result); }

    public Dictionary<string, object> GetResultSnapshot(ProofJob job)
    {
        if (job == null) return null;
        var d = new Dictionary<string, object>();
        d["before"] = job.Before ?? "";
        d["after"] = job.After ?? "";
        d["folder"] = job.Folder ?? "";
        d["reportPath"] = job.Report ?? "";
        d["summary"] = job.Summary ?? "";
        d["mode"] = job.Raw ? "raw" : job.Strict ? "fine" : "standard";
        d["autoAlign"] = !job.DisableAlignment && !job.Raw;
        d["useOcr"] = job.UseOcr;
        d["pageCount"] = job.Pages.Count;
        var pages = new List<object>();
        var thumbs = new List<string>();
        var ocrChanges = new List<string>();
        int totalBoxes = 0, totalRevisions = 0;
        foreach (var p in job.Pages)
        {
            int boxCount = p.Boxes == null ? 0 : p.Boxes.Count;
            int revCount = p.Revisions == null ? 0 : p.Revisions.Count;
            totalBoxes += boxCount;
            totalRevisions += revCount;
            if (!string.IsNullOrEmpty(p.Marked) && File.Exists(p.Marked)) thumbs.Add(p.Marked);
            var pOcr = new List<string>();
            if (!string.IsNullOrEmpty(p.Notes))
            {
                foreach (var rawLine in p.Notes.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("#") && line.Contains("→"))
                    {
                        pOcr.Add("P" + p.Number + " " + line);
                        ocrChanges.Add("P" + p.Number + " " + line);
                    }
                }
            }
            var row = new Dictionary<string, object>();
            row["number"] = p.Number;
            row["status"] = p.Status ?? "";
            row["info"] = p.Info ?? "";
            row["changed"] = p.Changed;
            row["aligned"] = p.Aligned;
            row["boxCount"] = boxCount;
            row["revisionCount"] = revCount;
            row["oldImage"] = p.Old ?? "";
            row["newImage"] = p.New ?? "";
            row["diffImage"] = p.Marked ?? "";
            row["notes"] = p.Notes ?? "";
            row["ocrChanges"] = pOcr;
            pages.Add(row);
        }
        d["diffBoxCount"] = totalBoxes;
        d["revisionCount"] = totalRevisions;
        d["diffThumbnails"] = thumbs;
        d["ocrChanges"] = ocrChanges;
        d["pages"] = pages;
        return d;
    }

    public void Stop()
    {
        if (running != null)
        {
            try { running.Cancel(); }
            catch { }
            Label("State", "正在停止…");
        }
    }

    private string GetCurrentViewModeKey()
    {
        if (Get<RadioButton>("Pair").IsChecked == true) return "pair";
        if (Get<RadioButton>("Old").IsChecked == true) return "old";
        if (Get<RadioButton>("New").IsChecked == true) return "new";
        return "diff";
    }

    private void SetViewModeRadio(string viewMode)
    {
        string m = string.IsNullOrEmpty(viewMode) ? "diff" : viewMode.Trim().ToLowerInvariant();
        suppressModeAutoReset = true;
        try
        {
            if (m == "old") Get<RadioButton>("Old").IsChecked = true;
            else if (m == "new") Get<RadioButton>("New").IsChecked = true;
            else if (m == "pair") Get<RadioButton>("Pair").IsChecked = true;
            else Get<RadioButton>("Diff").IsChecked = true;
        }
        finally { suppressModeAutoReset = false; }
    }

    public void ViewResult(int pageNumber, string viewMode, int regionIndex)
    {
        if (result == null || result.Pages.Count == 0) return;
        ProofResult target = pageNumber > 0 ? result.Pages.FirstOrDefault(p => p.Number == pageNumber) : Current;
        if (target == null) target = result.Pages.FirstOrDefault(p => p.Changed) ?? result.Pages[0];

        syncingUi = true;
        try
        {
            Pages.SelectedItem = target;
            Pages.ScrollIntoView(target);
        }
        finally { syncingUi = false; }
        SyncPagePillSelection();
        RebuildDiffList();

        if (regionIndex >= 0 && target.Boxes != null && target.Boxes.Count > 0)
        {
            selectedRegion = Math.Min(regionIndex, target.Boxes.Count - 1);
            isZoomedToRegion = true;
            zoomFactor = 1.0;
            panOffsetX = 0;
            panOffsetY = 0;
        }
        else
        {
            selectedRegion = -1;
            isZoomedToRegion = false;
            zoomFactor = 1.0;
            panOffsetX = 0;
            panOffsetY = 0;
        }

        SetViewModeRadio(viewMode);
        SyncDiffListSelection();
        Paint();
    }

    private void SetRunButtonVisual(bool isRunning)
    {
        var btn = Btn("Run");
        var icon = Get<ContentControl>("RunIcon");
        var label = Get<TextBlock>("RunLabel");
        if (btn == null) return;

        if (isRunning)
        {
            Style danger = UiTheme.StyleOf("DangerButtonLarge");
            if (danger != null) btn.Style = danger;
            if (icon != null) icon.Content = UiFeedback.CreateSpinner(14, "TextOnDangerBrush", 1.8);
            if (label != null) label.Text = "停止";
        }
        else
        {
            Style primary = UiTheme.StyleOf("PrimaryButton");
            if (primary != null) btn.Style = primary;
            if (icon != null) icon.Content = null;
            if (label != null) label.Text = settingsDirty ? "重新校验" : "开始校验";
        }
    }

    private int? ResolveCustomThreshold()
    {
        int tm = ThresholdModeIndex;
        if (tm == 1) return 1;
        if (tm == 2) return 12;
        if (tm == 3) return 24;
        return null;
    }

    public async Task Run()
    {
        await RunAsync(null, false, CancellationToken.None);
    }

    public async Task<ProofJob> RunAsync(Action<string> onProgress, bool silentErrors, CancellationToken externalStop)
    {
        if (Busy) throw new InvalidOperationException("包装校验正在运行中。");
        if (before == null || after == null) throw new InvalidOperationException("请先选择旧版和新版 PDF / AI 文件。");

        CompareConfigSnapshot runSnapshot = CaptureCurrentConfig();
        Reset();
        running = externalStop.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalStop)
            : new CancellationTokenSource();

        string runDir = System.IO.Path.Combine(
            folder,
            DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 5));

        var job = new ProofJob
        {
            Before = before,
            After = after,
            Folder = runDir,
            Stop = running.Token,
            UseOcr = runSnapshot.UseOcr,
            Strict = runSnapshot.Mode == 1,
            Raw = runSnapshot.Mode == 2,
            DisableAlignment = !runSnapshot.AutoAlign,
            CustomThreshold = ResolveCustomThreshold(),
            IgnoreBorderMm = IgnoreBorderMm
        };

        job.Progress = delegate(string msg)
        {
            View.Dispatcher.Invoke(new Action(delegate
            {
                Label("State", msg);
                NotifyStateUpdated();
            }));
            if (onProgress != null) onProgress(msg);
        };

        UpdatePrimaryActionPresentation();
        Btn("Swap").IsEnabled = Btn("Location").IsEnabled = Btn("Before").IsEnabled = Btn("After").IsEnabled = false;
        var emptySwap = Btn("EmptySwapBtn");
        if (emptySwap != null) emptySwap.IsEnabled = false;
        var sampleBtn = Btn("UseSampleBtn");
        if (sampleBtn != null) sampleBtn.IsEnabled = false;
        var inputs = Get<StackPanel>("Inputs");
        if (inputs != null) inputs.IsEnabled = false;
        Label("State", "正在读取设计稿…");
        NotifyStateUpdated();

        try
        {
            await Task.Run(delegate { job.Run(); });
            result = job;
            lastRunConfig = runSnapshot;
            settingsDirty = false;
            UpdateStaleBanner();

            Label("Overview", job.Summary);

            BuildPagePills(job);
            syncingUi = true;
            try
            {
                Pages.ItemsSource = job.Pages;
                ProofResult initialPage = job.Pages.FirstOrDefault(p => p.Changed) ?? job.Pages.FirstOrDefault();
                Pages.SelectedItem = initialPage;
                if (initialPage != null) Pages.ScrollIntoView(initialPage);
            }
            finally { syncingUi = false; }

            SyncPagePillSelection();
            RebuildDiffList();
            // Section 04: post-run switches to 差异列表 automatically!
            SetActiveRightTab("diffs");
            Paint();

            Label("State", job.Summary);
            RecordRecent(job);
            if (!silentErrors)
            {
                string reportPath = job.Report;
                UiFeedback.ShowToast(
                    "包装校验完成：" + job.Summary,
                    ToastLevel.Success,
                    2500,
                    "查看报告",
                    delegate { if (!string.IsNullOrEmpty(reportPath)) launch(reportPath); },
                    owner);
            }
            return job;
        }
        catch (OperationCanceledException)
        {
            Label("State", "已停止，未完成的图片保留在输出目录");
            if (silentErrors) throw;
            ShowToastSafe("包装校验已停止", ToastLevel.Warning);
            return null;
        }
        catch (Exception ex)
        {
            string msg = ex.GetBaseException().Message;
            Label("State", "校验失败：" + msg);
            var detail = Get<TextBox>("Detail");
            if (detail != null)
            {
                detail.Text = msg;
                Show("DetailCard", true);
            }
            if (silentErrors) throw;
            ShowToastSafe("校验失败：" + msg, ToastLevel.Error);
            return null;
        }
        finally
        {
            running.Dispose();
            running = null;
            Btn("Swap").IsEnabled = Btn("Location").IsEnabled = Btn("Before").IsEnabled = Btn("After").IsEnabled = true;
            if (emptySwap != null) emptySwap.IsEnabled = true;
            if (sampleBtn != null) sampleBtn.IsEnabled = true;
            if (inputs != null) inputs.IsEnabled = true;
            UpdatePrimaryActionPresentation();
            NotifyStateUpdated();
        }
    }

    private void RecordRecent(ProofJob job)
    {
        if (context == null || context.HostV2 == null || job == null) return;
        try
        {
            var rec = new RecentTaskRecord
            {
                TaskId = context.TaskId,
                PluginKey = "proof",
                PluginName = "包装校验",
                IconGeoKey = "IconGeoProof",
                Title = "包装校验 · " + System.IO.Path.GetFileName(job.Before) + " vs " + System.IO.Path.GetFileName(job.After),
                Subtitle = job.Summary ?? "",
                OutputDir = job.Folder ?? "",
                FilePaths = new List<string> { job.Before ?? "", job.After ?? "" },
                Parameters = CaptureDefaultsDictionary()
            };
            context.HostV2.RecordRecentTask(rec);
        }
        catch
        {
        }
    }

    private void BuildPagePills(ProofJob job)
    {
        var wrap = Get<WrapPanel>("PagePillsWrap");
        if (wrap == null) return;
        wrap.Children.Clear();
        if (job == null || job.Pages == null || job.Pages.Count <= 1)
        {
            // Single-page doc: omit noisy single page pill to match crisp 05-包装校验.png!
            wrap.Visibility = Visibility.Collapsed;
            return;
        }

        wrap.Visibility = Visibility.Visible;
        string pillGroup = "ProofPagePill_" + instanceId;
        Style pillStyle = UiTheme.StyleOf("PagePillRadio");

        for (int i = 0; i < job.Pages.Count; i++)
        {
            ProofResult p = job.Pages[i];
            int count = p.Boxes != null ? p.Boxes.Count : 0;
            var rb = new RadioButton();
            rb.GroupName = pillGroup;
            rb.Content = "第" + p.Number + "页 · " + count;
            rb.Tag = p;
            rb.Margin = new Thickness(0, 0, 6, 6);
            if (pillStyle != null) rb.Style = pillStyle;
            AutomationProperties.SetName(rb, "第" + p.Number + "页，共 " + count + " 处差异");
            rb.Checked += delegate
            {
                if (syncingUi) return;
                Pages.SelectedItem = p;
            };
            wrap.Children.Add(rb);
        }
    }

    private void SyncPagePillSelection()
    {
        var wrap = Get<WrapPanel>("PagePillsWrap");
        if (wrap == null) return;
        ProofResult cur = Current;
        bool prev = syncingUi;
        syncingUi = true;
        try
        {
            for (int i = 0; i < wrap.Children.Count; i++)
            {
                RadioButton rb = wrap.Children[i] as RadioButton;
                if (rb != null)
                {
                    rb.IsChecked = ReferenceEquals(rb.Tag, cur);
                }
            }
        }
        finally { syncingUi = prev; }
    }

    private static DiffItemInfo BuildDiffInfo(ProofResult p, int index)
    {
        bool isRev = p.Revisions != null && p.Revisions.Contains(index);
        string numText = (index + 1).ToString("D2", CultureInfo.InvariantCulture);
        // Section 04: Neutral fallback "区域 01" when OCR text unavailable — NEVER invent semantic guesses!
        string title = isRev ? "疑似版次" : ("区域 " + numText);
        string primaryLabel = title;
        string summary = "";

        if (!string.IsNullOrEmpty(p.Notes))
        {
            string prefix = "#" + (index + 1) + " ";
            string[] lines = p.Notes.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string body = line.Substring(prefix.Length).Trim();
                    if (body.StartsWith("疑似版次", StringComparison.Ordinal))
                    {
                        title = "疑似版次";
                        body = body.Substring("疑似版次".Length).Trim();
                        primaryLabel = string.IsNullOrEmpty(body) ? "疑似版次" : body;
                    }
                    else if (body.Contains("→"))
                    {
                        title = "文字变化";
                        primaryLabel = body;
                    }
                    summary = body;
                    break;
                }
            }
        }

        if (string.IsNullOrEmpty(summary) && p.Boxes != null && index < p.Boxes.Count)
        {
            var b = p.Boxes[index];
            double u = p.Millimeters;
            summary = "X " + (b.X * u + p.OffsetX).ToString("0.#", CultureInfo.InvariantCulture)
                + ", Y " + (b.Y * u + p.OffsetY).ToString("0.#", CultureInfo.InvariantCulture)
                + " mm · " + (b.Width * u).ToString("0.#", CultureInfo.InvariantCulture)
                + "×" + (b.Height * u).ToString("0.#", CultureInfo.InvariantCulture) + " mm";
        }

        return new DiffItemInfo
        {
            Index = index,
            NumberText = numText,
            Title = title,
            PrimaryLabel = primaryLabel,
            Summary = summary,
            IsRevision = isRev
        };
    }

    private ListBoxItem BuildDiffCardItem(DiffItemInfo info)
    {
        // Clean borderless pill row matching 05-包装校验.png ("01   ...") — hover/selected pill from ListBoxItem style!
        var item = new ListBoxItem();
        item.Padding = new Thickness(14, 10, 14, 10);
        item.Margin = new Thickness(0, 0, 0, 4);
        item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        item.ToolTip = string.IsNullOrEmpty(info.Summary) ? info.PrimaryLabel : (info.PrimaryLabel + "\n" + info.Summary);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var numTxt = new TextBlock
        {
            Text = info.NumberText,
            FontFamily = new FontFamily("Consolas, Segoe UI"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        numTxt.SetResourceReference(TextBlock.ForegroundProperty, info.IsRevision ? "WarningBrush" : "TextSecondaryBrush");
        Grid.SetColumn(numTxt, 0);
        grid.Children.Add(numTxt);

        var bodyStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var mainTxt = new TextBlock
        {
            Text = info.PrimaryLabel,
            FontSize = 13.5,
            FontWeight = FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        mainTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        bodyStack.Children.Add(mainTxt);

        // Show compact coordinates/size subtitle only when PrimaryLabel is the neutral fallback ("区域 01")
        if (!string.IsNullOrEmpty(info.Summary) && !string.Equals(info.Summary, info.PrimaryLabel, StringComparison.Ordinal))
        {
            var subTxt = new TextBlock
            {
                Text = info.Summary,
                FontSize = 11.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            subTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            bodyStack.Children.Add(subTxt);
        }

        Grid.SetColumn(bodyStack, 1);
        grid.Children.Add(bodyStack);

        item.Content = grid;
        AutomationProperties.SetName(item, info.NumberText + " " + info.PrimaryLabel);
        return item;
    }

    private void RebuildDiffList()
    {
        currentDiffItems.Clear();
        ProofResult p = Current;
        int count = (p != null && p.Boxes != null) ? p.Boxes.Count : 0;
        Label("DiffCountLabel", count + " 处");

        bool prev = syncingUi;
        syncingUi = true;
        try
        {
            var visualItems = new List<ListBoxItem>();
            for (int i = 0; i < count; i++)
            {
                DiffItemInfo info = BuildDiffInfo(p, i);
                currentDiffItems.Add(info);
                visualItems.Add(BuildDiffCardItem(info));
            }
            DiffListBox.ItemsSource = visualItems;
            DiffListBox.SelectedIndex = (selectedRegion >= 0 && selectedRegion < count) ? selectedRegion : -1;
        }
        finally { syncingUi = prev; }

        Show("DiffListHeaderRow", result != null && count > 0);

        var emptyHint = Get<TextBlock>("DiffEmptyHint");
        if (emptyHint != null)
        {
            if (result == null)
            {
                emptyHint.Text = "选择旧版和新版后点击开始校验";
                emptyHint.Visibility = Visibility.Visible;
            }
            else if (count == 0)
            {
                // Section 04 exact zero-diff wording!
                emptyHint.Text = "当前条件下未检测到差异";
                emptyHint.Visibility = Visibility.Visible;
            }
            else
            {
                emptyHint.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void SyncDiffListSelection()
    {
        bool prev = syncingUi;
        syncingUi = true;
        try
        {
            int count = DiffListBox.Items.Count;
            if (selectedRegion >= 0 && selectedRegion < count)
            {
                DiffListBox.SelectedIndex = selectedRegion;
                DiffListBox.ScrollIntoView(DiffListBox.SelectedItem);
            }
            else
            {
                DiffListBox.SelectedIndex = -1;
            }
        }
        finally { syncingUi = prev; }
    }

    public void FocusRegion(int index, bool autoSwitchToPair)
    {
        ProofResult p = Current;
        if (p == null || p.Boxes == null || p.Boxes.Count == 0) return;
        int clamped = Math.Max(0, Math.Min(p.Boxes.Count - 1, index));

        if (!isZoomedToRegion)
        {
            modeBeforeZoom = GetCurrentViewModeKey();
        }

        selectedRegion = clamped;
        isZoomedToRegion = true;
        zoomFactor = 1.0;
        panOffsetX = 0;
        panOffsetY = 0;

        if (autoSwitchToPair && Get<RadioButton>("Pair").IsChecked != true)
        {
            SetViewModeRadio("pair");
        }

        SyncDiffListSelection();
        Paint();
        NotifyStateUpdated();
    }

    public void ReturnToWholePage(bool restorePreviousMode)
    {
        if (Current == null) return;
        isZoomedToRegion = false;
        zoomFactor = 1.0;
        panOffsetX = 0;
        panOffsetY = 0;
        // CRITICAL: preserve selectedRegion so returning to whole page still locates & highlights it!
        if (restorePreviousMode && !string.IsNullOrEmpty(modeBeforeZoom))
        {
            SetViewModeRadio(modeBeforeZoom);
        }
        SyncDiffListSelection();
        Paint();
        NotifyStateUpdated();
    }

    public void Inspect(Point pos)
    {
        InspectFromImage(Get<Image>("Left"), pos);
    }

    private void InspectFromImage(Image image, Point pos)
    {
        ProofResult page = Current;
        if (page == null || image == null || image.Source == null || image.ActualWidth <= 0 || image.ActualHeight <= 0 || page.Boxes == null || page.Boxes.Count == 0)
            return;

        double scale = Math.Min(image.ActualWidth / page.Width, image.ActualHeight / page.Height);
        double x = (pos.X - (image.ActualWidth - page.Width * scale) / 2.0) / scale;
        double y = (pos.Y - (image.ActualHeight - page.Height * scale) / 2.0) / scale;

        int best = -1;
        double smallest = double.MaxValue;
        for (int i = 0; i < page.Boxes.Count; i++)
        {
            var b = page.Boxes[i];
            double space = 9.0 / scale;
            if (x < b.Left - space || x > b.Right + space || y < b.Top - space * 2 || y > b.Bottom + space)
                continue;
            double distance = Math.Abs(b.Left + b.Width / 2.0 - x) + Math.Abs(b.Top + b.Height / 2.0 - y);
            if (distance < smallest)
            {
                best = i;
                smallest = distance;
            }
        }
        if (best >= 0)
        {
            FocusRegion(best, true);
        }
    }

    public void MoveBox(int step)
    {
        ProofResult p = Current;
        if (p == null || p.Boxes == null || p.Boxes.Count == 0) return;
        int n = p.Boxes.Count;
        int next = selectedRegion < 0
            ? (step > 0 ? 0 : n - 1)
            : (selectedRegion + step + n) % n;
        FocusRegion(next, true);
    }

    private Int32Rect ComputeCropRect(ProofResult page, int boxIndex, double zoom)
    {
        var b = page.Boxes[boxIndex];
        int padX = Math.Max(200, b.Width);
        int padY = Math.Max(140, (int)Math.Round(b.Height * 1.4));
        double baseW = Math.Min(page.Width, Math.Max(b.Width + 2 * padX, 460));
        double baseH = Math.Min(page.Height, Math.Max(b.Height + 2 * padY, baseW * 0.58));

        double z = Math.Max(0.5, Math.Min(3.5, zoom));
        int minW = Math.Min(page.Width, Math.Max(b.Width + 24, 96));
        int minH = Math.Min(page.Height, Math.Max(b.Height + 24, 64));
        int cropW = Math.Max(minW, Math.Min(page.Width, (int)Math.Round(baseW / z)));
        int cropH = Math.Max(minH, Math.Min(page.Height, (int)Math.Round(baseH / z)));

        int cx = (int)Math.Round(b.X + b.Width / 2.0 + panOffsetX);
        int cy = (int)Math.Round(b.Y + b.Height / 2.0 + panOffsetY);
        int x = Math.Max(0, Math.Min(page.Width - cropW, cx - cropW / 2));
        int y = Math.Max(0, Math.Min(page.Height - cropH, cy - cropH / 2));
        return new Int32Rect(x, y, Math.Max(1, cropW), Math.Max(1, cropH));
    }

    private BitmapSource ImageAt(string file, ProofResult page, Int32Rect? crop)
    {
        using (var s = File.OpenRead(file))
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = s;
            if (crop.HasValue)
            {
                img.SourceRect = crop.Value;
            }
            else if (page.Width > 2000)
            {
                img.DecodePixelWidth = 2000;
            }
            img.EndInit();
            img.Freeze();
            return img;
        }
    }

    private void Paint()
    {
        ProofResult p = Current;
        bool has = p != null;
        Show("Intro", !has);
        Show("Pictures", has);
        Show("Regions", has);
        var modesPanel = Get<StackPanel>("Modes");
        if (modesPanel != null) modesPanel.IsEnabled = has;

        var left = Get<Image>("Left");
        var right = Get<Image>("Right");
        if (left != null) left.Source = null;
        if (right != null) right.Source = null;
        ClearOverlays();

        int boxCount = (has && p.Boxes != null) ? p.Boxes.Count : 0;
        bool validSel = has && selectedRegion >= 0 && selectedRegion < boxCount;
        bool zoomed = validSel && isZoomedToRegion;

        var wholeBtn = Btn("Whole");
        if (wholeBtn != null) wholeBtn.Tag = (has && !zoomed) ? "Active" : null;

        Show("DiffStepperPill", has && boxCount > 0);
        Show("CanvasInfoRow", has && (validSel || !string.IsNullOrWhiteSpace(p.Info)));

        if (!has)
        {
            currentCropRect = null;
            currentDisplayZoom = 1.0;
            Label("ZoomBadge", "100%");
            Label("Size", "");
            Label("RegionSummary", "");
            Label("Counter", "逐处查看");
            return;
        }

        bool pair = Get<RadioButton>("Pair").IsChecked == true;
        bool old = Get<RadioButton>("Old").IsChecked == true;
        bool diff = Get<RadioButton>("Diff").IsChecked == true;

        Show("Second", pair);

        if (zoomed)
        {
            currentCropRect = ComputeCropRect(p, selectedRegion, zoomFactor);
            double zx = (double)p.Width / Math.Max(1, currentCropRect.Value.Width);
            double zy = (double)p.Height / Math.Max(1, currentCropRect.Value.Height);
            currentDisplayZoom = Math.Round(Math.Min(zx, zy), 2);
            int pct = (int)Math.Round(currentDisplayZoom * 100.0);
            Label("ZoomBadge", pct + "%");
        }
        else
        {
            currentCropRect = null;
            currentDisplayZoom = 1.0;
            Label("ZoomBadge", "100%");
        }

        Label("Counter", boxCount == 0
            ? "0 / 0"
            : (validSel ? ((selectedRegion + 1) + " / " + boxCount) : "逐处查看"));

        if (validSel)
        {
            DiffItemInfo info = selectedRegion < currentDiffItems.Count ? currentDiffItems[selectedRegion] : BuildDiffInfo(p, selectedRegion);
            Label("RegionSummary", info.NumberText + "  " + info.PrimaryLabel);
            Label("Size", p.Where(selectedRegion));
        }
        else
        {
            Label("RegionSummary", boxCount == 0 ? "当前条件下未检测到差异" : ("第 " + p.Number + " 页 · " + boxCount + " 处差异"));
            Label("Size", p.Info);
        }

        string leftCap = diff
            ? (zoomed ? "差异 · 局部 " + (selectedRegion + 1) : "差异")
            : (pair || old ? (zoomed ? "旧版 · 局部 " + (selectedRegion + 1) : "旧版") : (zoomed ? "新版 · 局部 " + (selectedRegion + 1) : "新版"));
        Label("Caption", leftCap);
        Label("RightCaption", zoomed ? "新版 · 局部 " + (selectedRegion + 1) : "新版");

        if (left != null) left.Cursor = zoomed ? Cursors.SizeAll : (boxCount > 0 ? Cursors.Hand : Cursors.Arrow);
        if (right != null) right.Cursor = zoomed ? Cursors.SizeAll : (boxCount > 0 ? Cursors.Hand : Cursors.Arrow);

        try
        {
            if (left != null)
                left.Source = ImageAt(diff ? p.Marked : (pair || old ? p.Old : p.New), p, currentCropRect);
            if (pair && right != null)
                right.Source = ImageAt(p.New, p, currentCropRect);

            var detail = Get<TextBox>("Detail");
            if (detail != null)
            {
                string hint = !validSel || string.IsNullOrEmpty(p.Notes)
                    ? null
                    : p.Notes.Split('\n').FirstOrDefault(v => v.TrimStart().StartsWith("#" + (selectedRegion + 1) + " ", StringComparison.Ordinal));
                detail.Text = hint == null
                    ? (p.Notes ?? "")
                    : "本处 OCR    " + hint.Trim() + "\n" + (p.Notes ?? "").Replace(hint + "\n", "");
                detail.ScrollToHome();

                double h = View != null ? View.ActualHeight : 600;
                Show("DetailCard", !string.IsNullOrWhiteSpace(detail.Text) && (h <= 0 || h >= 420));
            }

            View.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RedrawOverlays));
        }
        catch (Exception e)
        {
            var detail = Get<TextBox>("Detail");
            if (detail != null)
            {
                detail.Text = "预览读取失败，请检查输出目录。\n" + e.Message;
                Show("DetailCard", true);
            }
        }
    }

    private void ClearOverlays()
    {
        var lo = Get<Canvas>("LeftOverlay");
        var ro = Get<Canvas>("RightOverlay");
        if (lo != null) lo.Children.Clear();
        if (ro != null) ro.Children.Clear();
    }

    private void RedrawOverlays()
    {
        ClearOverlays();
        ProofResult p = Current;
        if (p == null || p.Boxes == null || selectedRegion < 0 || selectedRegion >= p.Boxes.Count)
            return;

        DrawSelectionOverlay(Get<Image>("Left"), Get<Canvas>("LeftOverlay"), p, selectedRegion, currentCropRect, !isZoomedToRegion);
        if (Get<RadioButton>("Pair").IsChecked == true)
        {
            DrawSelectionOverlay(Get<Image>("Right"), Get<Canvas>("RightOverlay"), p, selectedRegion, currentCropRect, !isZoomedToRegion);
        }
    }

    private void DrawSelectionOverlay(Image img, Canvas overlay, ProofResult page, int boxIndex, Int32Rect? crop, bool emphasizeWholePage)
    {
        if (img == null || overlay == null || img.Source == null || img.ActualWidth <= 1 || img.ActualHeight <= 1)
            return;

        double srcW = crop.HasValue ? crop.Value.Width : page.Width;
        double srcH = crop.HasValue ? crop.Value.Height : page.Height;
        if (srcW <= 0 || srcH <= 0) return;

        Point origin;
        try { origin = img.TranslatePoint(new Point(0, 0), overlay); }
        catch { return; }

        double scaleX = img.ActualWidth / srcW;
        double scaleY = img.ActualHeight / srcH;
        var b = page.Boxes[boxIndex];
        double bx = b.X - (crop.HasValue ? crop.Value.X : 0);
        double by = b.Y - (crop.HasValue ? crop.Value.Y : 0);

        double pad = emphasizeWholePage ? 4.0 : 2.0;
        double rx = origin.X + bx * scaleX - pad;
        double ry = origin.Y + by * scaleY - pad;
        double rw = Math.Max(14.0, b.Width * scaleX + pad * 2.0);
        double rh = Math.Max(14.0, b.Height * scaleY + pad * 2.0);

        // SHARP CornerRadius="0" + high-contrast non-monochrome diff marker color (never washed out by theme!)
        var frame = new Border();
        frame.Width = rw;
        frame.Height = rh;
        frame.CornerRadius = new CornerRadius(0);
        frame.BorderThickness = new Thickness(emphasizeWholePage ? 2.0 : 1.5);
        frame.BorderBrush = DiffMarkerStrokeBrush;
        frame.Background = emphasizeWholePage ? DiffMarkerFillBrush : Brushes.Transparent;
        Canvas.SetLeft(frame, rx);
        Canvas.SetTop(frame, ry);
        overlay.Children.Add(frame);

        if (emphasizeWholePage)
        {
            var tag = new Border();
            tag.CornerRadius = new CornerRadius(0);
            tag.Padding = new Thickness(5, 1, 5, 1);
            tag.Background = DiffMarkerStrokeBrush;
            var tagText = new TextBlock
            {
                Text = "#" + (boxIndex + 1),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = DiffTagFgBrush
            };
            tag.Child = tagText;
            Canvas.SetLeft(tag, Math.Max(0, rx));
            Canvas.SetTop(tag, Math.Max(0, ry - 20));
            overlay.Children.Add(tag);

            UiMotion.PulseHighlight(frame, 140);
        }
    }

    public Dictionary<string, object> BuildLiveUiSnapshot()
    {
        Func<Dictionary<string, object>> collect = delegate
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["pluginKey"] = "proof";
            d["beforeFile"] = before ?? "";
            d["afterFile"] = after ?? "";
            d["beforeFileName"] = string.IsNullOrEmpty(before) ? "" : System.IO.Path.GetFileName(before);
            d["afterFileName"] = string.IsNullOrEmpty(after) ? "" : System.IO.Path.GetFileName(after);
            int mode = CompareMode;
            d["compareMode"] = mode;
            d["compareModeName"] = mode == 1 ? "精细校验" : (mode == 2 ? "原始像素" : "标准校验");
            d["autoAlign"] = AutoAlign;
            d["useOcr"] = UseOcr;
            d["thresholdModeIndex"] = ThresholdModeIndex;
            d["ignoreBorderMm"] = IgnoreBorderMm;
            d["isBusy"] = Busy;
            d["isSettingsDirty"] = settingsDirty;
            string vm = GetCurrentViewModeKey();
            d["viewMode"] = vm == "pair" ? "并排" : (vm == "old" ? "旧版" : (vm == "new" ? "新版" : "差异"));
            d["viewModeKey"] = vm;
            d["activeRightTab"] = activeRightTab ?? "";
            d["status"] = LastStatus ?? "";
            d["outputRoot"] = folder ?? "";
            d["selectedRegion"] = selectedRegion;
            d["isZoomed"] = isZoomedToRegion;
            d["zoomScale"] = Math.Round(currentDisplayZoom, 2);

            ProofResult cur = Current;
            d["hasResult"] = result != null;
            d["pageCount"] = (result != null && result.Pages != null) ? result.Pages.Count : 0;
            d["currentPage"] = cur != null ? cur.Number : 0;
            d["diffCount"] = (cur != null && cur.Boxes != null) ? cur.Boxes.Count : 0;
            d["summary"] = result != null ? (result.Summary ?? "") : "";
            d["reportPath"] = result != null ? (result.Report ?? "") : "";

            List<string> topDiffs = new List<string>();
            for (int i = 0; i < Math.Min(8, currentDiffItems.Count); i++)
            {
                DiffItemInfo item = currentDiffItems[i];
                if (item != null)
                    topDiffs.Add(item.NumberText + " " + item.PrimaryLabel);
            }
            d["topDiffs"] = topDiffs;
            return d;
        };

        if (View != null && View.Dispatcher != null && !View.Dispatcher.CheckAccess())
            return View.Dispatcher.Invoke(collect);
        return collect();
    }
}

/// <summary>
/// 7.0 Multi-Instance Task Session for Packaging Proof Tool.
/// Completely isolates files, comparison settings, result pages, diff selection/zoom, and cancellation per tab.
/// </summary>
public sealed class ProofTaskSession : ToolTaskSessionBase
{
    private readonly ProofPanel _panel;
    private bool _syncingFromPanel;

    public ProofPanel Panel { get { return _panel; } }
    public override FrameworkElement View { get { return _panel.View; } }
    public override bool IsBusy { get { return _panel.Busy; } }

    public ProofTaskSession(ToolTaskContext context)
        : base(context, context != null ? context.MakeTabTitle("包装校验") : "包装校验", HelpTopicIds.Proof)
    {
        _panel = new ProofPanel(context);
        _panel.StateUpdated += SyncFromPanel;
        SyncFromPanel();
    }

    private void SyncFromPanel()
    {
        if (_syncingFromPanel) return;
        _syncingFromPanel = true;
        try
        {
            if (_panel.Busy)
            {
                RunState = TaskRunState.Running;
                StatusText = string.IsNullOrEmpty(_panel.LastStatus) ? "校验中…" : _panel.LastStatus;
            }
            else if (_panel.LastResult != null)
            {
                RunState = TaskRunState.Completed;
                Progress = 1.0;
                StatusText = _panel.IsSettingsDirty ? "校验条件已更改，需重校" : (_panel.LastResult.Summary ?? "校验完成");
                Subtitle = System.IO.Path.GetFileName(_panel.BeforeFile ?? "") + " → " + System.IO.Path.GetFileName(_panel.AfterFile ?? "");
                if (!string.IsNullOrEmpty(_panel.LastResult.Folder))
                    LastOutputDir = _panel.LastResult.Folder;
            }
            else
            {
                RunState = TaskRunState.Idle;
                Progress = 0;
                StatusText = string.IsNullOrEmpty(_panel.LastStatus) ? "就绪" : _panel.LastStatus;
                if (!string.IsNullOrEmpty(_panel.BeforeFile) || !string.IsNullOrEmpty(_panel.AfterFile))
                    Subtitle = System.IO.Path.GetFileName(_panel.BeforeFile ?? "未选旧版") + " → " + System.IO.Path.GetFileName(_panel.AfterFile ?? "未选新版");
                else
                    Subtitle = "";
            }
            // Keep session OutputRoot synced with _panel.OutputRoot WITHOUT triggering OnOutputRootChanged recursion!
            if (!string.IsNullOrWhiteSpace(_panel.OutputRoot)
                && !string.Equals(OutputRoot, _panel.OutputRoot, StringComparison.OrdinalIgnoreCase))
            {
                OutputRoot = _panel.OutputRoot;
            }
        }
        finally
        {
            _syncingFromPanel = false;
        }
    }

    protected override void OnOutputRootChanged(string newRoot)
    {
        if (_syncingFromPanel || _panel == null || string.IsNullOrWhiteSpace(newRoot))
            return;

        string trimmed = newRoot.Trim().TrimEnd('\\', '/');
        string leaf = System.IO.Path.GetFileName(trimmed);
        string target = string.Equals(leaf, "包装校验", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : System.IO.Path.Combine(trimmed, "包装校验");

        if (!string.Equals(_panel.OutputRoot, target, StringComparison.OrdinalIgnoreCase))
            _panel.OutputRoot = target;
    }

    public override bool CanAcceptFiles(string[] paths)
    {
        if (paths == null || paths.Length == 0 || paths.Length > 2) return false;
        for (int i = 0; i < paths.Length; i++)
        {
            if (!File.Exists(paths[i])) return false;
            string ext = System.IO.Path.GetExtension(paths[i]);
            if (!string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".ai", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public override void AcceptFiles(string[] paths)
    {
        if (!CanAcceptFiles(paths) || _panel.Busy) return;
        if (paths.Length >= 2)
            _panel.Set(paths[0], paths[1]);
        else if (string.IsNullOrEmpty(_panel.BeforeFile))
            _panel.Set(paths[0], _panel.AfterFile);
        else
            _panel.Set(_panel.BeforeFile, paths[0]);
        SyncFromPanel();
    }

    public override ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
    {
        ToolPrefillResult res = _panel.ApplyPrefill(payload);
        SyncFromPanel();
        return res;
    }

    public override Dictionary<string, object> CaptureAsDefaults()
    {
        return _panel.CaptureDefaultsDictionary();
    }

    public override void ApplyDefaults(Dictionary<string, object> defaults)
    {
        base.ApplyDefaults(defaults);
        _panel.ApplyDefaultsDictionary(defaults);
    }

    public Dictionary<string, object> BuildLiveUiSnapshot()
    {
        Dictionary<string, object> d = _panel.BuildLiveUiSnapshot();
        d["taskId"] = TaskId;
        return d;
    }

    public override TaskStateSnapshot GetSnapshot()
    {
        TaskStateSnapshot snap = base.GetSnapshot();
        snap.CanExecute = !_panel.Busy && !string.IsNullOrEmpty(_panel.BeforeFile) && !string.IsNullOrEmpty(_panel.AfterFile);
        snap.OutputRoot = _panel.OutputRoot;
        snap.LastOutputDir = _panel.LastResult != null ? (_panel.LastResult.Folder ?? "") : "";
        snap.CustomData["beforeFile"] = _panel.BeforeFile ?? "";
        snap.CustomData["afterFile"] = _panel.AfterFile ?? "";
        snap.CustomData["selectedRegion"] = _panel.SelectedRegionIndex;
        snap.CustomData["isZoomed"] = _panel.IsZoomedToRegion;
        snap.CustomData["zoomScale"] = _panel.CurrentZoomScale;
        snap.CustomData["isSettingsDirty"] = _panel.IsSettingsDirty;
        snap.CustomData["staleBannerVisible"] = _panel.IsStaleBannerVisible;
        snap.CustomData["rightPanelOpen"] = _panel.IsRightPanelOpen;
        snap.CustomData["activeRightTab"] = _panel.ActiveRightTab;
        return snap;
    }

    public override AiToolResult ExecuteAiCommand(string toolName, Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return null;
        string cmd = toolName.Trim().ToLowerInvariant();
        Dispatcher d = _panel.View != null ? _panel.View.Dispatcher : null;
        Func<Func<AiToolResult>, AiToolResult> onUi = delegate(Func<AiToolResult> fn)
        {
            if (d == null || d.CheckAccess()) return fn();
            return d.Invoke(fn);
        };

        if (cmd == "proof_set_files")
        {
            return onUi(delegate
            {
                ToolPrefillPayload pre = new ToolPrefillPayload
                {
                    PluginKey = "proof",
                    Parameters = OutputPathGuard.CloneDictionary(args)
                };
                ToolPrefillResult resPre = _panel.ApplyPrefill(pre);
                var data = new Dictionary<string, object>();
                data["oldFile"] = _panel.BeforeFile ?? "";
                data["newFile"] = _panel.AfterFile ?? "";
                data["mode"] = _panel.CompareMode == 1 ? "精细校验" : (_panel.CompareMode == 2 ? "原始像素" : "标准校验");
                data["autoAlign"] = _panel.AutoAlign;
                data["useOcr"] = _panel.UseOcr;
                AiToolResult ok = AiToolResult.Ok(resPre.Message, data);
                ok.TargetTaskId = TaskId;
                ok.NavigateKey = "proof";
                return ok;
            });
        }

        if (cmd == "proof_get_result")
        {
            return onUi(delegate
            {
                Dictionary<string, object> snap = _panel.GetResultSnapshot();
                if (snap == null) return AiToolResult.Fail("当前尚无校验结果，请先运行一次包装校验。");
                AiToolResult ok = AiToolResult.Ok(Convert.ToString(snap["summary"]), snap);
                ok.OutputFolder = Convert.ToString(snap["folder"]);
                ok.ReportPath = Convert.ToString(snap["reportPath"]);
                ok.TargetTaskId = TaskId;
                ok.NavigateKey = "proof";
                return ok;
            });
        }

        if (cmd == "proof_run_compare")
        {
            bool ready = false;
            onUi(delegate
            {
                if (args != null && args.Count > 0)
                {
                    ToolPrefillPayload pre = new ToolPrefillPayload
                    {
                        PluginKey = "proof",
                        Parameters = OutputPathGuard.CloneDictionary(args)
                    };
                    _panel.ApplyPrefill(pre);
                }
                ready = !string.IsNullOrEmpty(_panel.BeforeFile) && !string.IsNullOrEmpty(_panel.AfterFile);
                return null;
            });
            if (!ready)
                return AiToolResult.Fail("请先选择旧版和新版 PDF / AI 文件（或传入 \"sample\" 使用内置示例）。");

            Task<ProofJob> task;
            if (d == null || d.CheckAccess())
            {
                task = _panel.RunAsync(progress, true, ct);
                if (!task.IsCompleted && d != null)
                {
                    var frame = new DispatcherFrame();
                    task.ContinueWith(delegate { frame.Continue = false; });
                    Dispatcher.PushFrame(frame);
                }
            }
            else
            {
                task = d.Invoke(new Func<Task<ProofJob>>(delegate { return _panel.RunAsync(progress, true, ct); }));
                task.Wait(ct);
            }

            ProofJob doneJob = task.GetAwaiter().GetResult();
            if (doneJob == null) return AiToolResult.Fail("校验未返回结果。");
            Dictionary<string, object> snap = _panel.GetResultSnapshot(doneJob);
            AiToolResult ok = AiToolResult.Ok(doneJob.Summary ?? "包装校验已完成。", snap);
            ok.OutputFolder = doneJob.Folder ?? "";
            ok.ReportPath = doneJob.Report ?? "";
            ok.TargetTaskId = TaskId;
            ok.NavigateKey = "proof";
            return ok;
        }

        return null;
    }

    public override void CancelWork()
    {
        _panel.Stop();
    }

    protected override void DisposeManaged()
    {
        _panel.Stop();
    }
}
