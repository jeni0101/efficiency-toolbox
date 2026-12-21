using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Toolbox.Core;
using Forms = System.Windows.Forms;

namespace SerialTool
{
    public class Studio
    {
        private static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        private const double ParamPanelExpandedWidth = 312.0;
        private const double NarrowDrawerBreakWidth = 760.0;
        private const double WideRestoreBreakWidth = 790.0;

        private readonly Window window;
        private readonly ToolTaskContext context;
        private readonly string instanceId = Guid.NewGuid().ToString("N").Substring(0, 8);
        private readonly Dictionary<char, Geometry> letters = new Dictionary<char, Geometry>();
        private readonly HashSet<string> aiPrefilledFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> aiPrefillSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> missingFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> missingHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private InlineBanner banner;
        private int page;
        private Job job;
        private string root;
        private string lastDir;
        private string lastErrorMessage = "";
        private CancellationTokenSource running;
        private bool freeze;
        private bool paramPanelOpen = true;
        private bool userPreferredParamOpen = true;
        private bool isDrawerOverlayMode;
        private bool singleCodeView;
        private bool codingAdvancedOpen;
        private double previewZoom = 1.0;
        private bool isPanningPreview;
        private Point panStartPoint;
        private double panStartHOffset;
        private double panStartVOffset;
        private ScrollViewer activePanScroll;
        private string activeParamTab = "coding";

        public readonly UserControl View;

        public event Action StateUpdated;

        public ToolTaskContext TaskContext { get { return context; } }
        public bool Busy { get { return running != null; } }
        public Job Current { get { return job; } }
        public int CurrentPage { get { return page; } }
        public int CurrentPageQuantity { get { return job != null ? job.Quantity(page) : 0; } }
        public bool IsSingleCodeView { get { return singleCodeView; } }
        public double PreviewZoom { get { return previewZoom; } }
        public bool IsParamPanelOpen { get { return paramPanelOpen; } }
        public string ActiveParamTab { get { return activeParamTab; } }
        public bool CanExecute { get { return !Busy && job != null && missingFields.Count == 0; } }
        public IList<string> MissingFields { get { return new List<string>(missingFields); } }
        public IList<string> AiPrefilledFields { get { return new List<string>(aiPrefilledFields); } }
        public string LastOutputDir { get { return lastDir; } }
        public string LastStatus { get { var t = Get<TextBlock>("State"); return t == null ? "" : t.Text; } }
        public string LastHint { get { var t = Get<TextBlock>("Hint"); return t == null ? "" : t.Text; } }
        public double ProgressRatio { get; private set; }

        public string OutputRoot
        {
            get { return root; }
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                root = value.Trim();
                lastDir = null;
                UpdateRootDisplay("输出目录");
                NotifyStateUpdated();
            }
        }

        private T Get<T>(string name) where T : class
        {
            return View != null ? View.FindName(name) as T : null;
        }

        private TextBox Box(string n) { return Get<TextBox>(n); }
        private string Read(string n) { var b = Box(n); return b == null ? "" : (b.Text ?? "").Trim(); }
        private void Show(string n, string value)
        {
            var t = Get<TextBlock>(n);
            if (t == null) return;
            t.Text = value ?? "";
            t.ToolTip = string.IsNullOrEmpty(value) ? null : value;
        }
        private void Enable(string n, bool yes)
        {
            var el = Get<UIElement>(n);
            if (el != null) el.IsEnabled = yes;
        }
        private void Click(string n, Action a)
        {
            var b = Get<Button>(n);
            if (b != null) b.Click += delegate { a(); };
        }
        private bool On(string n)
        {
            var cb = Get<CheckBox>(n);
            return cb != null && cb.IsChecked == true;
        }
        private int Mode
        {
            get
            {
                var cb = Get<ComboBox>("Format");
                return cb != null && cb.SelectedIndex >= 0 ? cb.SelectedIndex : 0;
            }
        }
        private static string F(double d) { return Job.F(d); }

        private void NotifyStateUpdated()
        {
            Action handler = StateUpdated;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        private void Say(string msg, bool warning, bool isError)
        {
            Show("Hint", msg);
            var h = Get<TextBlock>("Hint");
            if (h != null)
            {
                string key = isError ? "DangerBrush" : (warning ? "WarningBrush" : "TextSecondaryBrush");
                h.SetResourceReference(TextBlock.ForegroundProperty, key);
            }
        }

        private void UpdateRootDisplay(string statusLabel)
        {
            var stateBlock = Get<TextBlock>("State");
            if (statusLabel != null)
            {
                Show("State", statusLabel);
                if (stateBlock != null)
                {
                    bool showState = !string.IsNullOrWhiteSpace(statusLabel)
                        && !string.Equals(statusLabel, "输出目录", StringComparison.Ordinal);
                    stateBlock.Visibility = showState ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            string fullPath = lastDir ?? root;
            string displayPath = FormatMiddleEllipsisPath(fullPath, 34);
            var rootText = Get<TextBlock>("Root");
            if (rootText != null)
            {
                rootText.Text = displayPath;
                rootText.ToolTip = fullPath;
            }
            var folderBtn = Get<Button>("Folder");
            if (folderBtn != null)
            {
                folderBtn.ToolTip = UiFeedback.BuildShortcutTooltip("更改输出目录", null, fullPath);
                AutomationProperties.SetName(folderBtn, "输出目录 " + fullPath);
            }
            var openBtn = Get<Button>("Open");
            if (openBtn != null)
            {
                bool hasResult = !string.IsNullOrEmpty(lastDir) && Directory.Exists(lastDir);
                openBtn.Visibility = hasResult ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static string FormatMiddleEllipsisPath(string fullPath, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(fullPath)) return "输出 / 流水码";
            string s = fullPath.Trim();
            if (s.Length <= maxChars || maxChars < 12) return s;
            int tailLen = Math.Max(10, (maxChars - 3) * 2 / 3);
            int headLen = Math.Max(6, maxChars - 3 - tailLen);
            if (headLen + tailLen + 3 >= s.Length) return s;
            return s.Substring(0, headLen) + "…" + s.Substring(s.Length - tailLen);
        }

        private long Number(string key, string label, bool allowZero)
        {
            string raw = Read(key);
            if (string.IsNullOrEmpty(raw))
                throw new FieldValidationException(key, "请填写" + label + "。", true);
            long n;
            bool ok = long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                && (allowZero ? n >= 0 : n > 0)
                && n <= (key == "Start" ? 99999999999999L : (long)int.MaxValue);
            if (!ok)
                throw new FieldValidationException(key, label + "需填写有效的" + (allowZero ? "非负整数" : "正整数") + "。", false);
            return n;
        }

        private double Mm(string key, string label)
        {
            string raw = Read(key);
            if (string.IsNullOrEmpty(raw))
                throw new FieldValidationException(key, "请填写" + label + "。", true);
            double v;
            if (!double.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)
                || double.IsNaN(v) || double.IsInfinity(v))
                throw new FieldValidationException(key, label + "需填写毫米数，例如 2.5。", false);
            return v;
        }

        private sealed class FieldValidationException : ArgumentException
        {
            public readonly string FieldKey;
            public readonly bool IsMissing;
            public FieldValidationException(string fieldKey, string message, bool isMissing)
                : base(message)
            {
                FieldKey = fieldKey ?? "";
                IsMissing = isMissing;
            }
        }

        private Job Build()
        {
            var cutCombo = Get<ComboBox>("Cut");
            int cut = cutCombo != null && cutCombo.SelectedIndex >= 0 ? cutCombo.SelectedIndex : 2;
            bool fixedSheet = On("Fixed");
            bool labelOn = On("Label");

            var j = new Job
            {
                FixedSheet = fixedSheet,
                TotalW = fixedSheet ? Mm("TW", "整版总宽") : 0,
                TotalH = fixedSheet ? Mm("TH", "整版总高") : 0,
                Cut = cut,
                Extension = cut == 2 ? Mm("Margin", "画布外扩") : 0,
                Padding = cut == 0 ? 0 : Mm("Pad", cut == 2 ? "刀线内距" : "每边外扩"),
                Stroke = cut == 0 ? 0 : Mm("Stroke", "刀线线宽"),
                Model = Read("Model"),
                Month = Read("Month"),
                Color = Read("Color"),
                Format = Mode,
                Start = Number("Start", "起始流水号", true),
                Count = (int)Number("Count", "生成数量", false),
                Digits = (int)Number("Digits", "流水位数", false),
                PerBox = (int)Number("PerBox", "每箱数量", false),
                Columns = (int)Number("Columns", "每行列数", false),
                Width = Mm("W", "单码宽度"),
                Height = Mm("H", "单码总高"),
                GapX = Mm("DX", "横向间距"),
                GapY = Mm("DY", "纵向间距"),
                Margin = cut == 2 ? 0 : Mm("Margin", "页边距"),
                Font = labelOn ? Mm("Font", "字高") : 2.1,
                Label = labelOn,
                Svg = On("Svg")
            };
            j.Validate();
            return j;
        }

        private DrawingImage Draw(double w, double h, IEnumerable<Cell> cells, Job sheet)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h)); // plugin-lint: allow-canvas-color
                foreach (Cell cell in cells)
                {
                    var bars = new StreamGeometry();
                    using (var p = bars.Open())
                    {
                        cell.Bars(delegate(double x, double y, double b, double a)
                        {
                            p.BeginFigure(new Point(x, y), true, true);
                            p.LineTo(new Point(x + b, y), false, false);
                            p.LineTo(new Point(x + b, y + a), false, false);
                            p.LineTo(new Point(x, y + a), false, false);
                        });
                    }
                    dc.DrawGeometry(Brushes.Black, null, bars); // plugin-lint: allow-canvas-color
                    cell.Letters(delegate(char c, double x, double y, double e)
                    {
                        if (!letters.ContainsKey(c))
                        {
                            var path = Geometry.Parse(new Glyph(c).Svg);
                            path.Freeze();
                            letters[c] = path;
                        }
                        dc.PushTransform(new MatrixTransform(e, 0, 0, e, x, y));
                        dc.DrawGeometry(Brushes.Black, null, letters[c]); // plugin-lint: allow-canvas-color
                        dc.Pop();
                    });
                }
                if (sheet != null && sheet.Cut != 0)
                {
                    var pen = new Pen(new SolidColorBrush(Color.FromRgb(231, 32, 129)), Math.Max(sheet.Stroke, Math.Max(w / 950, h / 590))); // plugin-lint: allow-canvas-color
                    foreach (var contour in sheet.Cuts(cells.ToList()))
                        dc.DrawGeometry(null, pen, Geometry.Parse(contour.Path(false)));
                }
                dc.Pop();
            }
            group.Freeze();
            return new DrawingImage(group);
        }

        private static readonly string[] AllInputBoxNames = new string[]
        {
            "Model", "Month", "Color", "Start", "Digits", "Count", "PerBox",
            "Columns", "W", "H", "Font", "DX", "DY", "Margin", "TW", "TH", "Pad", "Stroke"
        };

        private static string MapParamToControlName(string fieldKey)
        {
            if (string.IsNullOrWhiteSpace(fieldKey)) return null;
            string k = fieldKey.Trim().ToLowerInvariant();
            if (k == "model") return "Model";
            if (k == "month") return "Month";
            if (k == "color") return "Color";
            if (k == "start") return "Start";
            if (k == "digits") return "Digits";
            if (k == "count") return "Count";
            if (k == "perbox") return "PerBox";
            if (k == "columns" || k == "cols") return "Columns";
            if (k == "width" || k == "w") return "W";
            if (k == "height" || k == "h") return "H";
            if (k == "font") return "Font";
            if (k == "gapx" || k == "dx") return "DX";
            if (k == "gapy" || k == "dy") return "DY";
            if (k == "margin" || k == "extension") return "Margin";
            if (k == "totalw" || k == "tw") return "TW";
            if (k == "totalh" || k == "th") return "TH";
            if (k == "padding" || k == "pad") return "Pad";
            if (k == "stroke") return "Stroke";
            return null;
        }

        private static string MapControlNameToTab(string controlName)
        {
            if (string.IsNullOrEmpty(controlName)) return "coding";
            if (controlName == "Model" || controlName == "Month" || controlName == "Color"
                || controlName == "Start" || controlName == "Digits" || controlName == "Count"
                || controlName == "PerBox" || controlName == "Format")
                return "coding";
            return "layout";
        }

        private static string MapControlNameToLabel(string controlName)
        {
            if (controlName == "Count") return "生成数量";
            if (controlName == "Start") return "起始流水号";
            if (controlName == "Digits") return "流水位数";
            if (controlName == "PerBox") return "每箱数量";
            if (controlName == "Model") return "型号";
            if (controlName == "Month") return "年月";
            if (controlName == "Color") return "颜色代码";
            if (controlName == "Columns") return "每行最多列数";
            if (controlName == "W") return "单码宽度";
            if (controlName == "H") return "单码总高";
            if (controlName == "Font") return "字高";
            if (controlName == "DX") return "横向间距";
            if (controlName == "DY") return "纵向间距";
            if (controlName == "TW") return "刀线总宽";
            if (controlName == "TH") return "刀线总高";
            if (controlName == "Pad") return "最小内距";
            if (controlName == "Margin") return "画布外扩";
            if (controlName == "Stroke") return "刀线线宽";
            return controlName;
        }

        private void ResetFieldVisualStates()
        {
            for (int i = 0; i < AllInputBoxNames.Length; i++)
            {
                string n = AllInputBoxNames[i];
                var b = Box(n);
                if (b == null) continue;
                if (aiPrefilledFields.Contains(n))
                {
                    string src;
                    if (!aiPrefillSources.TryGetValue(n, out src) || string.IsNullOrWhiteSpace(src))
                        src = "AI 预填（修改后自动清除标记）";
                    UiFeedback.SetFieldState(b, FieldValidationState.AiPrefill, src, null);
                }
                else
                {
                    UiFeedback.ClearFieldState(b);
                }
            }
            var countErr = Get<TextBlock>("CountError");
            if (countErr != null)
            {
                countErr.Text = "";
                countErr.Visibility = Visibility.Collapsed;
            }
            var countBadge = Get<TextBlock>("CountAiBadge");
            if (countBadge != null)
                countBadge.Visibility = Visibility.Collapsed;
        }

        private void UpdatePreviewVisibility()
        {
            bool valid = job != null && missingFields.Count == 0;
            var sheetScroll = Get<UIElement>("SheetScroll");
            var sheetWrap = Get<UIElement>("SheetWrap");
            var singleScroll = Get<UIElement>("SingleScroll");
            var singleWrap = Get<UIElement>("SingleWrap");
            var emptyHost = Get<ContentControl>("Empty");

            if (!valid)
            {
                if (sheetScroll != null) sheetScroll.Visibility = Visibility.Collapsed;
                if (sheetWrap != null) sheetWrap.Visibility = Visibility.Collapsed;
                if (singleScroll != null) singleScroll.Visibility = Visibility.Collapsed;
                if (singleWrap != null) singleWrap.Visibility = Visibility.Collapsed;
                if (emptyHost != null) emptyHost.Visibility = Visibility.Visible;
                return;
            }

            if (emptyHost != null) emptyHost.Visibility = Visibility.Collapsed;
            if (sheetScroll != null) sheetScroll.Visibility = singleCodeView ? Visibility.Collapsed : Visibility.Visible;
            if (sheetWrap != null) sheetWrap.Visibility = singleCodeView ? Visibility.Collapsed : Visibility.Visible;
            if (singleScroll != null) singleScroll.Visibility = singleCodeView ? Visibility.Visible : Visibility.Collapsed;
            if (singleWrap != null) singleWrap.Visibility = singleCodeView ? Visibility.Visible : Visibility.Visible;
            UpdatePreviewBaseSizes();
        }

        private void UpdatePreviewBaseSizes()
        {
            var paper = Get<Border>("Paper");
            var sheetImg = Get<Image>("Sheet");
            if (paper == null || sheetImg == null) return;
            double availW = paper.ActualWidth;
            double availH = paper.ActualHeight;
            if (availW < 80.0 || availH < 80.0) return;

            // Lock Sheet image's base (100%) max dimensions to the Paper viewport so ScaleTransform
            // cleanly scales from 25% to 800% without Stretch="Uniform" collapsing inside ScrollViewer!
            sheetImg.MaxWidth = Math.Max(120.0, availW - 72.0);
            sheetImg.MaxHeight = Math.Max(100.0, availH - 72.0);
        }

        private void SetEmptyMessage(string title, string hint)
        {
            var emptyHost = Get<ContentControl>("Empty");
            if (emptyHost != null)
            {
                emptyHost.Content = ToolArt.BuildEmptyState("IconGeoSerial", title, hint, null, 32.0);
            }
        }

        private void UpdateBannerState(string message, ToastLevel level, bool show)
        {
            var host = Get<Border>("BannerHost");
            if (host == null || banner == null) return;
            if (show && !string.IsNullOrEmpty(message))
            {
                host.Visibility = Visibility.Visible;
                banner.Show(message, level);
            }
            else
            {
                banner.Hide();
                host.Visibility = Visibility.Collapsed;
            }
        }

        private void Redraw(int desired)
        {
            if (freeze || running != null) return;

            Enable("Font", On("Label"));
            Enable("TW", On("Fixed"));
            Enable("TH", On("Fixed"));

            var cutCombo = Get<ComboBox>("Cut");
            int cutIndex = cutCombo != null && cutCombo.SelectedIndex >= 0 ? cutCombo.SelectedIndex : 2;
            bool whole = cutIndex == 2;
            bool cutting = cutIndex > 0;

            Show("SeparationNote", cutting ? "印刷与刀线分开导出（含 CutContour 专色刀线）" : "仅输出印刷稿与编号清单");
            Show("WTitle", whole ? "刀线总宽" : "画布总宽");
            Show("HTitle", whole ? "刀线总高" : "画布总高");
            Show("PadTitle", whole ? "最小内距" : "单码外扩");
            Show("EdgeTitle", whole ? "画布外扩" : "最小页边距");

            var marginBox = Box("Margin");
            if (marginBox != null) marginBox.ToolTip = whole ? "画布宽高分别等于刀线宽高加两倍此数值" : "画布边缘到内容的最小距离";
            var padBox = Box("Pad");
            if (padBox != null) padBox.ToolTip = whole ? "整版刀线与条码之间至少留出的距离，单位 mm" : "从单码区域向外留出的裁切距离，单位 mm";
            Enable("Pad", cutting);
            Enable("Stroke", cutting);

            var numBtn = Get<Button>("Numeric");
            if (numBtn != null) numBtn.Visibility = Mode >= 3 ? Visibility.Visible : Visibility.Collapsed;

            ResetFieldVisualStates();

            // Check any explicit missing fields that are still empty
            List<string> stillMissing = new List<string>();
            foreach (string key in missingFields)
            {
                if (string.IsNullOrEmpty(Read(key)))
                    stillMissing.Add(key);
            }
            missingFields.Clear();
            for (int i = 0; i < stillMissing.Count; i++) missingFields.Add(stillMissing[i]);

            try
            {
                var j = Build();
                if (missingFields.Count > 0)
                {
                    string firstKey = missingFields.First();
                    string label = MapControlNameToLabel(firstKey);
                    string hint;
                    if (!missingHints.TryGetValue(firstKey, out hint) || string.IsNullOrEmpty(hint))
                        hint = "请填写" + label + "。";
                    throw new FieldValidationException(firstKey, hint, true);
                }

                page = Math.Max(0, Math.Min(desired, j.Pages - 1));
                int start = j.First(page);
                int pageQty = j.Quantity(page);
                int end = start + pageQty - 1;
                var cell = new Cell(j, start, 0, 0);

                var sampleImg = Get<Image>("Sample");
                if (sampleImg != null) sampleImg.Source = Draw(j.Width, j.Height, new[] { cell }, null);
                var sheetImg = Get<Image>("Sheet");
                if (sheetImg != null) sheetImg.Source = Draw(j.PageW, j.PageH, j.Sheet(page).ToList(), j);

                Show("First", j.Code(0));
                Show("Last", j.Code(j.Count - 1));
                Show("SingleCodeLabel", j.Code(start));
                Show("SingleSpecLabel", j.Name + "  ·  单码 " + F(j.Width) + " × " + F(j.Height) + " mm  ·  条宽 " + j.Module.ToString("0.###", CultureInfo.InvariantCulture) + " mm");

                // Clear distinct display of total count, box count, page count (matching 04-流水码.png)
                string summary = j.Count.ToString("N0", CultureInfo.InvariantCulture)
                    + " 个 · " + j.Boxes + " 箱 · " + j.Pages + " 页";
                Show("Summary", summary);

                string boxInfo = j.PerBoxPages > 1
                    ? ("第 " + (j.Box(page) + 1) + " 箱 (" + (page % j.PerBoxPages + 1) + "/" + j.PerBoxPages + "页) · 本页 " + pageQty + " 个 · " + j.Cols + "×" + j.Rows)
                    : ("第 " + (j.Box(page) + 1) + " 箱 · 本页 " + pageQty + " 个 · " + j.Cols + "×" + j.Rows);
                Show("Location", boxInfo);

                string cutLabel = whole ? "整版一圈" : (cutting ? "每码一圈" : "无刀线");
                string dieDetail = whole
                    ? ("整版一圈  ·  刀线 " + F(j.DieW) + " × " + F(j.DieH) + " mm")
                    : (cutting ? ("每码一圈  ·  单张 " + F(j.Width + 2 * j.Padding) + " × " + F(j.Height + 2 * j.Padding) + " mm") : "无刀线");
                Show("DieInfo", "·  " + cutLabel);
                var dieBlock = Get<TextBlock>("DieInfo");
                if (dieBlock != null) dieBlock.ToolTip = dieDetail;

                Show("Range", "本页范围：" + j.Code(start) + "  –  " + j.Code(end));
                Show("Size", "画布 " + F(j.PageW) + " × " + F(j.PageH) + " mm" + (whole ? ("   ·   刀线 " + F(j.DieW) + " × " + F(j.DieH) + " mm") : ""));
                Show("Pages", "/ " + j.Pages);

                freeze = true;
                try
                {
                    var pageBox = Box("Page");
                    if (pageBox != null) pageBox.Text = (page + 1).ToString(CultureInfo.InvariantCulture);
                }
                finally { freeze = false; }

                Enable("Prev", page > 0);
                Enable("Next", page + 1 < j.Pages);
                Enable("End", page + 1 < j.Pages);
                Enable("Page", true);
                Enable("Run", true);
                Enable("CollapsedExportBtn", true);
                Enable("Advance", true);
                Enable("SaveDefaultsBtn", true);
                Enable("SaveDefaultsExportBtn", true);

                string note = (whole ? "画布每边外扩 " + F(j.Extension) + " mm · " : "")
                    + "条宽 " + j.Module.ToString("0.###", CultureInfo.InvariantCulture)
                    + " mm · 条高 " + F(j.BarH) + " mm · 请按 100% 试印";
                if (j.PerBoxPages > 1)
                    note = "画布单页排不下整箱：共 " + j.Boxes + " 箱 · " + j.Pages + " 页（每箱 " + j.PerBoxPages + " 页，每页最多 " + j.Capacity + " 个）。" + note;
                if (j.Format >= 4)
                    note += " · 已追加校验位";

                bool thin = j.Module < 0.2 || j.BarH < 5 || (j.Label && cell.Em * 0.64 < 1);
                if (thin)
                    note = "条码较密或偏小，建议加大尺寸后试扫。" + note;
                if (whole && j.Extension < j.Stroke / 2)
                {
                    note = "画布外扩小于线宽的一半，刀线笔画会被裁边。";
                    thin = true;
                }

                lastErrorMessage = "";
                Say(note, thin, false);
                job = j;
                UpdateBannerState(null, ToastLevel.Info, false);
                UpdatePreviewVisibility();
                NotifyStateUpdated();
            }
            catch (FieldValidationException fex)
            {
                job = null;
                lastErrorMessage = fex.Message;
                if (fex.IsMissing && !string.IsNullOrEmpty(fex.FieldKey))
                    missingFields.Add(fex.FieldKey);

                ApplyInvalidPreviewState(fex.Message, fex.FieldKey, fex.IsMissing);
                NotifyStateUpdated();
            }
            catch (Exception ex)
            {
                job = null;
                lastErrorMessage = ex.Message;
                string guessedField = GuessOffendingField(ex.Message);
                ApplyInvalidPreviewState(ex.Message, guessedField, false);
                NotifyStateUpdated();
            }
        }

        private void ApplyInvalidPreviewState(string message, string offendingField, bool isMissing)
        {
            var sheetImg = Get<Image>("Sheet");
            if (sheetImg != null) sheetImg.Source = null;
            var sampleImg = Get<Image>("Sample");
            if (sampleImg != null) sampleImg.Source = null;

            foreach (string key in new[] { "First", "Last", "Range", "Size", "Location", "DieInfo" })
                Show(key, "—");
            Show("Pages", "/ —");
            Show("Summary", isMissing ? "请补齐必填项后导出" : "参数无效，暂不可导出");
            foreach (string key in new[] { "Prev", "Next", "End", "Page", "Run", "CollapsedExportBtn", "Advance", "SaveDefaultsBtn", "SaveDefaultsExportBtn" })
                Enable(key, false);

            var ctrl = !string.IsNullOrEmpty(offendingField) ? Box(offendingField) : null;
            var countErr = Get<TextBlock>("CountError");
            if (ctrl != null)
            {
                UiFeedback.SetFieldState(
                    ctrl,
                    isMissing ? FieldValidationState.Missing : FieldValidationState.Error,
                    message,
                    string.Equals(offendingField, "Count", StringComparison.OrdinalIgnoreCase) ? countErr : null);
            }
            foreach (string mf in missingFields)
            {
                var mCtrl = Box(mf);
                if (mCtrl != null)
                {
                    UiFeedback.SetFieldState(
                        mCtrl,
                        FieldValidationState.Missing,
                        message,
                        string.Equals(mf, "Count", StringComparison.OrdinalIgnoreCase) ? countErr : null);
                }
            }

            SetEmptyMessage(isMissing ? "请先补齐必填参数" : "请检查右侧参数设置", message);
            UpdateBannerState(message, isMissing ? ToastLevel.Warning : ToastLevel.Error, true);
            Say(message, false, true);
            UpdatePreviewVisibility();
        }

        private static string GuessOffendingField(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;
            if (message.Contains("生成数量") || message.Contains("数量")) return "Count";
            if (message.Contains("末号超出") || message.Contains("流水位数")) return "Digits";
            if (message.Contains("每箱")) return "PerBox";
            if (message.Contains("列")) return "Columns";
            if (message.Contains("年月")) return "Month";
            if (message.Contains("型号") || message.Contains("颜色")) return "Model";
            if (message.Contains("整版宽高") || message.Contains("放不下")) return "TW";
            if (message.Contains("单码宽度") || message.Contains("单码")) return "W";
            if (message.Contains("字高")) return "Font";
            if (message.Contains("画布每边外扩")) return "Margin";
            if (message.Contains("刀线外扩") || message.Contains("线宽")) return "Pad";
            return null;
        }

        private void Jump()
        {
            int n;
            if (!int.TryParse(Read("Page"), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 1)
                n = page + 1;
            Redraw(n - 1);
        }

        public void SetPreviewMode(bool single)
        {
            singleCodeView = single;
            var mSheet = Get<RadioButton>("ModeSheet");
            var mSingle = Get<RadioButton>("ModeSingle");
            if (mSheet != null && mSheet.IsChecked != !single) mSheet.IsChecked = !single;
            if (mSingle != null && mSingle.IsChecked != single) mSingle.IsChecked = single;
            UpdatePreviewVisibility();
            if (job != null)
            {
                UIElement target = single ? (UIElement)Get<Border>("SingleWrap") : (UIElement)Get<Border>("SheetWrap");
                if (target != null) UiMotion.FadeIn(target, UiMotion.ToggleTabMs, 0.35, null);
            }
            NotifyStateUpdated();
        }

        public void SetActiveParamTab(string tabKey)
        {
            string norm = string.IsNullOrWhiteSpace(tabKey) ? "coding" : tabKey.Trim().ToLowerInvariant();
            if (norm != "coding" && norm != "layout" && norm != "export") norm = "coding";
            activeParamTab = norm;

            var tc = Get<RadioButton>("TabCoding");
            var tl = Get<RadioButton>("TabLayout");
            var te = Get<RadioButton>("TabExport");
            if (tc != null && tc.IsChecked != (norm == "coding")) tc.IsChecked = (norm == "coding");
            if (tl != null && tl.IsChecked != (norm == "layout")) tl.IsChecked = (norm == "layout");
            if (te != null && te.IsChecked != (norm == "export")) te.IsChecked = (norm == "export");

            var pc = Get<UIElement>("PanelCoding");
            var pl = Get<UIElement>("PanelLayout");
            var pe = Get<UIElement>("PanelExport");
            if (pc != null) pc.Visibility = norm == "coding" ? Visibility.Visible : Visibility.Collapsed;
            if (pl != null) pl.Visibility = norm == "layout" ? Visibility.Visible : Visibility.Collapsed;
            if (pe != null) pe.Visibility = norm == "export" ? Visibility.Visible : Visibility.Collapsed;

            UIElement activePanel = norm == "coding" ? pc : (norm == "layout" ? pl : pe);
            if (activePanel != null) UiMotion.FadeIn(activePanel, UiMotion.ToggleTabMs, 0.55, null);
            NotifyStateUpdated();
        }

        private void SetCodingAdvancedExpanded(bool expanded)
        {
            codingAdvancedOpen = expanded;
            var panel = Get<UIElement>("CodingAdvancedPanel");
            var arrow = Get<TextBlock>("CodingAdvancedArrow");
            if (panel != null) panel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            if (arrow != null) arrow.Text = expanded ? "收起" : "展开";
        }

        private ScrollViewer GetActivePreviewScroll()
        {
            return singleCodeView ? Get<ScrollViewer>("SingleScroll") : Get<ScrollViewer>("SheetScroll");
        }

        public void SetPreviewZoom(double nextZoom)
        {
            ApplyPreviewZoom(nextZoom, null, null);
        }

        public void ResetPreviewZoom()
        {
            ApplyPreviewZoom(1.0, null, null);
            ScrollViewer sv = GetActivePreviewScroll();
            if (sv != null)
            {
                sv.ScrollToHorizontalOffset(0.0);
                sv.ScrollToVerticalOffset(0.0);
            }
        }

        private void ApplyPreviewZoom(double nextZoom)
        {
            ApplyPreviewZoom(nextZoom, null, null);
        }

        private void ApplyPreviewZoom(double nextZoom, ScrollViewer targetScroll, Point? cursorInViewport)
        {
            if (double.IsNaN(nextZoom) || double.IsInfinity(nextZoom)) nextZoom = 1.0;
            double oldZoom = previewZoom > 0.01 ? previewZoom : 1.0;
            double clamped = Math.Max(0.25, Math.Min(8.0, Math.Round(nextZoom * 100.0) / 100.0));
            if (Math.Abs(clamped - 1.0) < 0.03)
                clamped = 1.0;

            ScrollViewer sv = targetScroll ?? GetActivePreviewScroll();
            double anchorX = 0.0;
            double anchorY = 0.0;
            double relX = 0.5;
            double relY = 0.5;
            bool hasCursorAnchor = false;

            if (sv != null && sv.ViewportWidth > 1.0 && sv.ViewportHeight > 1.0)
            {
                double prevExtentW = Math.Max(sv.ViewportWidth, sv.ExtentWidth);
                double prevExtentH = Math.Max(sv.ViewportHeight, sv.ExtentHeight);
                anchorX = cursorInViewport.HasValue ? cursorInViewport.Value.X : (sv.ViewportWidth * 0.5);
                anchorY = cursorInViewport.HasValue ? cursorInViewport.Value.Y : (sv.ViewportHeight * 0.5);

                // Account for centered content when Extent <= Viewport
                double padLeft = sv.ExtentWidth < sv.ViewportWidth ? (sv.ViewportWidth - sv.ExtentWidth) * 0.5 : 0.0;
                double padTop = sv.ExtentHeight < sv.ViewportHeight ? (sv.ViewportHeight - sv.ExtentHeight) * 0.5 : 0.0;
                double contentX = sv.HorizontalOffset + anchorX - padLeft;
                double contentY = sv.VerticalOffset + anchorY - padTop;
                if (prevExtentW > 1.0) relX = Math.Max(0.0, Math.Min(1.0, contentX / Math.Max(1.0, sv.ExtentWidth)));
                if (prevExtentH > 1.0) relY = Math.Max(0.0, Math.Min(1.0, contentY / Math.Max(1.0, sv.ExtentHeight)));
                hasCursorAnchor = true;
            }

            previewZoom = clamped;
            var st1 = Get<ScaleTransform>("SheetZoomTransform");
            if (st1 != null) { st1.ScaleX = previewZoom; st1.ScaleY = previewZoom; }
            var st2 = Get<ScaleTransform>("SingleZoomTransform");
            if (st2 != null) { st2.ScaleX = previewZoom; st2.ScaleY = previewZoom; }

            var lbl = Get<TextBlock>("ZoomLabel");
            if (lbl != null) lbl.Text = ((int)Math.Round(previewZoom * 100.0)).ToString(CultureInfo.InvariantCulture) + "%";

            UpdatePreviewCursor();

            if (sv != null && hasCursorAnchor)
            {
                sv.UpdateLayout();
                if (previewZoom <= 1.001)
                {
                    sv.ScrollToHorizontalOffset(0.0);
                    sv.ScrollToVerticalOffset(0.0);
                }
                else
                {
                    double nextPadLeft = sv.ExtentWidth < sv.ViewportWidth ? (sv.ViewportWidth - sv.ExtentWidth) * 0.5 : 0.0;
                    double nextPadTop = sv.ExtentHeight < sv.ViewportHeight ? (sv.ViewportHeight - sv.ExtentHeight) * 0.5 : 0.0;
                    double targetH = relX * sv.ExtentWidth + nextPadLeft - anchorX;
                    double targetV = relY * sv.ExtentHeight + nextPadTop - anchorY;
                    sv.ScrollToHorizontalOffset(Math.Max(0.0, Math.Min(sv.ScrollableWidth, targetH)));
                    sv.ScrollToVerticalOffset(Math.Max(0.0, Math.Min(sv.ScrollableHeight, targetV)));
                }
            }

            if (Math.Abs(oldZoom - previewZoom) > 0.0001)
                NotifyStateUpdated();
        }

        private void UpdatePreviewCursor()
        {
            Cursor next = isPanningPreview
                ? Cursors.SizeAll
                : (previewZoom > 1.001 ? Cursors.Hand : Cursors.Arrow);
            var s1 = Get<ScrollViewer>("SheetScroll");
            if (s1 != null) s1.Cursor = next;
            var s2 = Get<ScrollViewer>("SingleScroll");
            if (s2 != null) s2.Cursor = next;
        }

        private void WirePreviewZoomAndPan()
        {
            var paper = Get<Border>("Paper");
            if (paper != null)
            {
                paper.SizeChanged += delegate { UpdatePreviewBaseSizes(); };
            }

            ScrollViewer[] viewers = new ScrollViewer[] { Get<ScrollViewer>("SheetScroll"), Get<ScrollViewer>("SingleScroll") };
            for (int i = 0; i < viewers.Length; i++)
            {
                ScrollViewer sv = viewers[i];
                if (sv == null) continue;

                // Direct mouse-wheel zoom without holding Ctrl; zooms smoothly around cursor position!
                sv.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e)
                {
                    if (job == null) return;
                    double factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
                    Point pos = e.GetPosition(sv);
                    ApplyPreviewZoom(previewZoom * factor, sv, pos);
                    e.Handled = true;
                };

                // Double-click resets to 100% fit; left-button drag pans when zoomed in
                sv.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (job == null) return;
                    // Do not hijack scrollbar thumb clicks
                    if (IsClickOnScrollBar(e.OriginalSource as DependencyObject))
                        return;

                    if (e.ClickCount >= 2)
                    {
                        ResetPreviewZoom();
                        e.Handled = true;
                        return;
                    }

                    if (previewZoom > 1.001 || sv.ScrollableWidth > 1.0 || sv.ScrollableHeight > 1.0)
                    {
                        isPanningPreview = true;
                        activePanScroll = sv;
                        panStartPoint = e.GetPosition(sv);
                        panStartHOffset = sv.HorizontalOffset;
                        panStartVOffset = sv.VerticalOffset;
                        sv.CaptureMouse();
                        UpdatePreviewCursor();
                        e.Handled = true;
                    }
                };

                // Middle-mouse drag pan always works at any zoom
                sv.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (job == null || e.ChangedButton != MouseButton.Middle) return;
                    if (IsClickOnScrollBar(e.OriginalSource as DependencyObject))
                        return;
                    isPanningPreview = true;
                    activePanScroll = sv;
                    panStartPoint = e.GetPosition(sv);
                    panStartHOffset = sv.HorizontalOffset;
                    panStartVOffset = sv.VerticalOffset;
                    sv.CaptureMouse();
                    UpdatePreviewCursor();
                    e.Handled = true;
                };

                sv.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
                {
                    if (!isPanningPreview || !ReferenceEquals(activePanScroll, sv))
                        return;
                    Point now = e.GetPosition(sv);
                    Vector delta = now - panStartPoint;
                    sv.ScrollToHorizontalOffset(Math.Max(0.0, Math.Min(sv.ScrollableWidth, panStartHOffset - delta.X)));
                    sv.ScrollToVerticalOffset(Math.Max(0.0, Math.Min(sv.ScrollableHeight, panStartVOffset - delta.Y)));
                };

                sv.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    EndPreviewPan(sv);
                };

                sv.PreviewMouseUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (e.ChangedButton == MouseButton.Middle)
                        EndPreviewPan(sv);
                };

                sv.LostMouseCapture += delegate
                {
                    isPanningPreview = false;
                    activePanScroll = null;
                    UpdatePreviewCursor();
                };
            }
        }

        private void EndPreviewPan(ScrollViewer sv)
        {
            if (isPanningPreview && ReferenceEquals(activePanScroll, sv))
            {
                isPanningPreview = false;
                activePanScroll = null;
                if (sv != null && sv.IsMouseCaptured)
                    sv.ReleaseMouseCapture();
                UpdatePreviewCursor();
            }
        }

        private static bool IsClickOnScrollBar(DependencyObject source)
        {
            DependencyObject cur = source;
            while (cur != null)
            {
                if (cur is System.Windows.Controls.Primitives.ScrollBar)
                    return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        public void ToggleParamPanel(bool? expand, bool userInitiated)
        {
            bool next = expand.HasValue ? expand.Value : !paramPanelOpen;
            if (userInitiated && !isDrawerOverlayMode)
                userPreferredParamOpen = next;
            paramPanelOpen = next;
            ApplyRightPanelLayout(true);
            NotifyStateUpdated();
        }

        private void ApplyRightPanelLayout(bool animate)
        {
            var panel = Get<Border>("RightPanel");
            var col = Get<ColumnDefinition>("RightPanelCol");
            var backdrop = Get<Border>("DrawerBackdrop");
            var closeDrawerBtn = Get<Button>("CloseDrawerBtn");
            var toggleBtn = Get<Button>("ToggleParamsBtn");
            var collapsedExport = Get<Button>("CollapsedExportBtn");
            if (panel == null || col == null) return;

            double paneW = View != null && View.ActualWidth > 1.0 ? View.ActualWidth : 1000.0;

            if (isDrawerOverlayMode)
            {
                // Narrow pane (< 760 DIP): right column becomes a pane-local overlay drawer (width <= pane - 24)
                col.Width = new GridLength(0.0, GridUnitType.Pixel);
                Grid.SetColumn(panel, 0);
                Grid.SetColumnSpan(panel, 2);
                panel.HorizontalAlignment = HorizontalAlignment.Right;
                panel.Width = Math.Min(ParamPanelExpandedWidth, Math.Max(220.0, paneW - 24.0));
                panel.Margin = new Thickness(12, 8, 12, 12);
                panel.CornerRadius = new CornerRadius(16);
                panel.BorderThickness = new Thickness(1);
                panel.SetResourceReference(Border.BackgroundProperty, "MenuBg");
                panel.SetResourceReference(Border.BorderBrushProperty, "DividerBrush");
                if (closeDrawerBtn != null) closeDrawerBtn.Visibility = Visibility.Visible;

                if (paramPanelOpen)
                {
                    if (backdrop != null) backdrop.Visibility = Visibility.Visible;
                    panel.Visibility = Visibility.Visible;
                    panel.Opacity = 1.0;
                    if (animate) UiMotion.AnimateDrawerSlideIn(panel, 28, UiMotion.DrawerSlideMs);
                }
                else
                {
                    if (backdrop != null) backdrop.Visibility = Visibility.Collapsed;
                    panel.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                // Wide docked mode (>= 790 DIP): docked right column W=312 seamlessly integrated on AppBg
                if (backdrop != null) backdrop.Visibility = Visibility.Collapsed;
                if (closeDrawerBtn != null) closeDrawerBtn.Visibility = Visibility.Collapsed;
                Grid.SetColumn(panel, 1);
                Grid.SetColumnSpan(panel, 1);
                panel.HorizontalAlignment = HorizontalAlignment.Stretch;
                panel.Width = double.NaN;
                panel.Margin = new Thickness(0);
                panel.CornerRadius = new CornerRadius(0);
                panel.BorderThickness = new Thickness(0);
                panel.SetResourceReference(Border.BackgroundProperty, "DrawerSurfaceBg");
                panel.BorderBrush = Brushes.Transparent;

                if (animate)
                    UiMotion.AnimatePanelToggle(panel, col, ParamPanelExpandedWidth, paramPanelOpen);
                else
                {
                    col.Width = new GridLength(paramPanelOpen ? ParamPanelExpandedWidth : 0.0, GridUnitType.Pixel);
                    panel.Visibility = paramPanelOpen ? Visibility.Visible : Visibility.Collapsed;
                    panel.Opacity = paramPanelOpen ? 1.0 : 0.0;
                }
            }

            if (toggleBtn != null) toggleBtn.Tag = paramPanelOpen ? "Active" : null;
            if (collapsedExport != null)
                collapsedExport.Visibility = (!paramPanelOpen) ? Visibility.Visible : Visibility.Collapsed;
        }

        public bool AdvanceNextBatch()
        {
            if (Busy || job == null) return false;
            long nextStart = job.Last + 1;
            Box("Start").Text = nextStart.ToString(CultureInfo.InvariantCulture);
            var firstText = Get<TextBlock>("First");
            var lastText = Get<TextBlock>("Last");
            if (firstText != null) UiMotion.PulseHighlight(firstText, 240);
            if (lastText != null) UiMotion.PulseHighlight(lastText, 240);
            if (job != null)
            {
                ShowToastSafe("已续接下一批：" + job.Code(0) + " – " + job.Code(job.Count - 1) + "（数量保持 " + job.Count + " 个）", ToastLevel.Info);
            }
            return job != null;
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
            UiFeedback.ShowToast(msg, level, 3000, null, null, window);
        }

        private void Defaults(bool numeric)
        {
            aiPrefilledFields.Clear();
            aiPrefillSources.Clear();
            missingFields.Clear();
            missingHints.Clear();
            freeze = true;
            try
            {
                if (!numeric)
                {
                    ApplyDefaultsDictionary(SettingsStore.GetFactoryPluginDefaults("sn"), false);
                }
                else
                {
                    Box("Model").Text = "";
                    Box("Month").Text = "";
                    Box("Color").Text = "";
                    int m = Mode;
                    string[] dig = new[] { "5", "5", "5", "10", "12", "7", "11" };
                    Box("Digits").Text = m >= 0 && m < dig.Length ? dig[m] : "5";
                    Box("Start").Text = "1";
                    Box("Count").Text = "100";
                }
            }
            finally { freeze = false; }
            Redraw(0);
        }

        public Dictionary<string, object> CaptureDefaultsDictionary()
        {
            Job spec = Build();
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            d["format"] = spec.Format;
            d["model"] = spec.Model ?? "";
            d["month"] = spec.Month ?? "";
            d["color"] = spec.Color ?? "";
            d["start"] = spec.Start;
            d["digits"] = spec.Digits;
            d["count"] = spec.Count;
            d["perBox"] = spec.PerBox;
            d["columns"] = spec.Columns;
            d["width"] = spec.Width;
            d["height"] = spec.Height;
            d["gapX"] = spec.GapX;
            d["gapY"] = spec.GapY;
            d["margin"] = spec.Cut == 2 ? spec.Extension : spec.Margin;
            d["font"] = spec.Font;
            d["label"] = spec.Label;
            d["svg"] = spec.Svg;
            d["fixedSheet"] = spec.FixedSheet;
            d["totalW"] = spec.TotalW;
            d["totalH"] = spec.TotalH;
            d["cut"] = spec.Cut;
            d["padding"] = spec.Padding;
            d["stroke"] = spec.Stroke;
            d["extension"] = spec.Extension;
            return d;
        }

        public void ApplyDefaultsDictionary(Dictionary<string, object> defaults, bool refresh)
        {
            if (defaults == null || defaults.Count == 0)
            {
                if (refresh) Redraw(0);
                return;
            }
            bool prevFreeze = freeze;
            freeze = true;
            try
            {
                int iv;
                long lv;
                double dv;
                bool bv;
                object raw;

                if (TryGet(defaults, "format", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
                    Get<ComboBox>("Format").SelectedIndex = Math.Max(0, Math.Min(Job.Names.Length - 1, iv));
                if (TryGet(defaults, "model", out raw)) Box("Model").Text = raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
                if (TryGet(defaults, "month", out raw)) Box("Month").Text = raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
                if (TryGet(defaults, "color", out raw)) Box("Color").Text = raw == null ? "" : Convert.ToString(raw, CultureInfo.InvariantCulture);
                if (TryGet(defaults, "start", out raw) && OutputPathGuard.TryConvertLong(raw, out lv)) Box("Start").Text = lv.ToString(CultureInfo.InvariantCulture);
                if (TryGet(defaults, "digits", out raw) && OutputPathGuard.TryConvertInt(raw, out iv)) Box("Digits").Text = iv.ToString(CultureInfo.InvariantCulture);
                if (TryGet(defaults, "count", out raw) && OutputPathGuard.TryConvertInt(raw, out iv)) Box("Count").Text = iv.ToString(CultureInfo.InvariantCulture);
                if (TryGet(defaults, "perBox", out raw) && OutputPathGuard.TryConvertInt(raw, out iv)) Box("PerBox").Text = iv.ToString(CultureInfo.InvariantCulture);
                if (TryGet(defaults, "columns", out raw) && OutputPathGuard.TryConvertInt(raw, out iv)) Box("Columns").Text = iv.ToString(CultureInfo.InvariantCulture);
                if (TryGet(defaults, "width", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("W").Text = F(dv);
                if (TryGet(defaults, "height", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("H").Text = F(dv);
                if (TryGet(defaults, "gapX", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("DX").Text = F(dv);
                if (TryGet(defaults, "gapY", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("DY").Text = F(dv);
                if (TryGet(defaults, "font", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("Font").Text = F(dv);
                if (TryGet(defaults, "label", out raw) && OutputPathGuard.TryConvertBool(raw, out bv)) Get<CheckBox>("Label").IsChecked = bv;
                if (TryGet(defaults, "svg", out raw) && OutputPathGuard.TryConvertBool(raw, out bv)) Get<CheckBox>("Svg").IsChecked = bv;
                if (TryGet(defaults, "fixedSheet", out raw) && OutputPathGuard.TryConvertBool(raw, out bv)) Get<CheckBox>("Fixed").IsChecked = bv;
                if (TryGet(defaults, "totalW", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("TW").Text = F(dv);
                if (TryGet(defaults, "totalH", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("TH").Text = F(dv);
                int cutVal = Get<ComboBox>("Cut").SelectedIndex;
                if (TryGet(defaults, "cut", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
                {
                    cutVal = Math.Max(0, Math.Min(2, iv));
                    Get<ComboBox>("Cut").SelectedIndex = cutVal;
                }
                if (TryGet(defaults, "padding", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("Pad").Text = F(dv);
                if (TryGet(defaults, "stroke", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv)) Box("Stroke").Text = F(dv);
                if (cutVal == 2 && TryGet(defaults, "extension", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv))
                    Box("Margin").Text = F(dv);
                else if (TryGet(defaults, "margin", out raw) && OutputPathGuard.TryConvertDouble(raw, out dv))
                    Box("Margin").Text = F(dv);
            }
            finally { freeze = prevFreeze; }
            if (refresh) Redraw(0);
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
            if (Busy) return;
            Dictionary<string, object> captured;
            try
            {
                captured = CaptureDefaultsDictionary();
            }
            catch (Exception ex)
            {
                ShowToastSafe("当前参数无效，无法设为默认：" + ex.Message, ToastLevel.Error);
                return;
            }

            SettingsValidationResult valRes = null;
            if (context != null && context.HostV2 != null)
            {
                valRes = context.HostV2.SavePluginDefaults("sn", captured);
            }
            else
            {
                SettingsStore store = context != null && context.Settings != null ? context.Settings : SettingsStore.Load();
                store.TryUpdatePluginDefaults("sn", captured, null, out valRes, true);
            }

            if (valRes != null && !valRes.IsValid)
            {
                ShowToastSafe("保存默认值失败：" + valRes.FirstError, ToastLevel.Error);
                return;
            }
            ShowToastSafe("已将当前参数设为流水码默认值（仅影响新建任务）", ToastLevel.Success);
        }

        public ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            if (payload == null) return ToolPrefillResult.Ok("");
            if (Busy) return ToolPrefillResult.NeedsInput("", null, "流水码正在导出中，请先停止当前任务。");

            aiPrefilledFields.Clear();
            aiPrefillSources.Clear();
            missingFields.Clear();
            missingHints.Clear();

            freeze = true;
            try
            {
                if (payload.Parameters != null && payload.Parameters.Count > 0)
                {
                    // Support end -> count calculation if start is known
                    Dictionary<string, object> normalized = OutputPathGuard.CloneDictionary(payload.Parameters);
                    object rawOut;
                    if (TryGet(normalized, "outputRoot", out rawOut) || TryGet(normalized, "outputDir", out rawOut))
                    {
                        string outStr = rawOut == null ? "" : Convert.ToString(rawOut, CultureInfo.InvariantCulture);
                        if (!string.IsNullOrWhiteSpace(outStr))
                            OutputRoot = outStr;
                    }
                    object rawEnd;
                    object rawCount;
                    if (!TryGet(normalized, "count", out rawCount) && TryGet(normalized, "end", out rawEnd))
                    {
                        long endVal;
                        long startVal = 1;
                        object rawStart;
                        if (TryGet(normalized, "start", out rawStart)) OutputPathGuard.TryConvertLong(rawStart, out startVal);
                        else long.TryParse(Read("Start"), NumberStyles.Integer, CultureInfo.InvariantCulture, out startVal);
                        if (OutputPathGuard.TryConvertLong(rawEnd, out endVal) && endVal >= startVal)
                            normalized["count"] = (int)Math.Min(100000L, endVal - startVal + 1);
                    }
                    ApplyDefaultsDictionary(normalized, false);
                }

                if (payload.PrefilledFields != null)
                {
                    string srcPrompt = string.IsNullOrWhiteSpace(payload.SourcePrompt)
                        ? "AI 预填参数（编辑后清除标记）"
                        : ("AI 预填 · 来源：「" + payload.SourcePrompt.Trim() + "」");
                    for (int i = 0; i < payload.PrefilledFields.Count; i++)
                    {
                        string rawKey = payload.PrefilledFields[i];
                        string ctrlName = MapParamToControlName(rawKey);
                        if (!string.IsNullOrEmpty(ctrlName))
                        {
                            aiPrefilledFields.Add(ctrlName);
                            string fieldHint;
                            if (payload.FieldHints != null && payload.FieldHints.TryGetValue(rawKey, out fieldHint) && !string.IsNullOrWhiteSpace(fieldHint))
                                aiPrefillSources[ctrlName] = fieldHint;
                            else
                                aiPrefillSources[ctrlName] = srcPrompt;
                        }
                    }
                }

                if (payload.MissingFields != null)
                {
                    for (int i = 0; i < payload.MissingFields.Count; i++)
                    {
                        string rawKey = payload.MissingFields[i];
                        string ctrlName = MapParamToControlName(rawKey);
                        if (!string.IsNullOrEmpty(ctrlName))
                        {
                            missingFields.Add(ctrlName);
                            aiPrefilledFields.Remove(ctrlName);
                            var tb = Box(ctrlName);
                            if (tb != null) tb.Text = "";
                            string hintText;
                            if (payload.FieldHints != null && payload.FieldHints.TryGetValue(rawKey, out hintText) && !string.IsNullOrEmpty(hintText))
                                missingHints[ctrlName] = hintText;
                        }
                    }
                }
            }
            finally { freeze = false; }

            Redraw(0);

            if (missingFields.Count > 0)
            {
                string firstMissing = missingFields.First();
                ToggleParamPanel(true, false);
                SetActiveParamTab(MapControlNameToTab(firstMissing));
                if (firstMissing == "Model" || firstMissing == "Month" || firstMissing == "Color" || firstMissing == "Digits")
                    SetCodingAdvancedExpanded(true);

                List<Control> targets = new List<Control>();
                foreach (string mf in missingFields)
                {
                    var tb = Box(mf);
                    if (tb != null) targets.Add(tb);
                }
                string firstLabel = MapControlNameToLabel(firstMissing);
                string errMsg;
                if (!missingHints.TryGetValue(firstMissing, out errMsg) || string.IsNullOrEmpty(errMsg))
                    errMsg = string.Equals(firstMissing, "Count", StringComparison.OrdinalIgnoreCase)
                        ? "请输入生成数量"
                        : ("请填写" + firstLabel + "后再执行导出。");

                UiFeedback.HighlightMissingFields(
                    targets,
                    errMsg,
                    string.Equals(firstMissing, "Count", StringComparison.OrdinalIgnoreCase) ? Get<TextBlock>("CountError") : null,
                    true);

                UpdateBannerState(errMsg, ToastLevel.Warning, true);
                return ToolPrefillResult.NeedsInput(firstMissing, missingFields, errMsg);
            }

            if (aiPrefilledFields.Count > 0)
            {
                string firstPrefilled = aiPrefilledFields.First();
                ToggleParamPanel(true, false);
                SetActiveParamTab(MapControlNameToTab(firstPrefilled));
                if (firstPrefilled == "Model" || firstPrefilled == "Month" || firstPrefilled == "Color" || firstPrefilled == "Digits")
                    SetCodingAdvancedExpanded(true);
                foreach (string pf in aiPrefilledFields)
                {
                    var tb = Box(pf);
                    if (tb != null)
                    {
                        string src;
                        if (!aiPrefillSources.TryGetValue(pf, out src) || string.IsNullOrWhiteSpace(src))
                            src = "AI 预填";
                        UiFeedback.MarkAiPrefill(tb, null, src);
                    }
                }
            }

            if (job == null)
            {
                return ToolPrefillResult.NeedsInput(
                    GuessOffendingField(lastErrorMessage) ?? "Count",
                    new[] { GuessOffendingField(lastErrorMessage) ?? "Count" },
                    lastErrorMessage);
            }

            return ToolPrefillResult.Ok("已预填流水码参数：" + job.Count + " 个 · " + job.Boxes + " 箱 · " + job.Pages + " 页。");
        }

        private void Launch()
        {
            string target = lastDir ?? root;
            try
            {
                Directory.CreateDirectory(target);
                if (context != null && context.Host != null)
                {
                    context.Host.OpenPath(target);
                    return;
                }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Say(ex.Message, false, true);
                ShowToastSafe("打开目录失败：" + ex.Message, ToastLevel.Error);
            }
        }

        private void Browse()
        {
            using (var d = new Forms.FolderBrowserDialog
            {
                Description = "每次导出会在此目录下新建批次文件夹",
                SelectedPath = Directory.Exists(root) ? root : Home
            })
            {
                if (d.ShowDialog() == Forms.DialogResult.OK)
                {
                    root = d.SelectedPath;
                    lastDir = null;
                    UpdateRootDisplay("输出目录");
                    NotifyStateUpdated();
                }
            }
        }

        public Job BuildSpec() { return Build(); }

        public void LoadDefaults(bool numeric)
        {
            if (Busy) throw new InvalidOperationException("流水码正在导出中，请先停止当前任务。");
            Defaults(numeric);
        }

        public void ApplySpec(Job spec, bool refresh)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            if (Busy) throw new InvalidOperationException("流水码正在导出中，请先停止当前任务。");
            missingFields.Clear();
            freeze = true;
            try
            {
                Get<ComboBox>("Format").SelectedIndex = Math.Max(0, Math.Min(Job.Names.Length - 1, spec.Format));
                Box("Model").Text = spec.Model ?? "";
                Box("Month").Text = spec.Month ?? "";
                Box("Color").Text = spec.Color ?? "";
                Box("Start").Text = spec.Start.ToString(CultureInfo.InvariantCulture);
                Box("Count").Text = spec.Count.ToString(CultureInfo.InvariantCulture);
                Box("Digits").Text = spec.Digits.ToString(CultureInfo.InvariantCulture);
                Box("PerBox").Text = spec.PerBox.ToString(CultureInfo.InvariantCulture);
                Box("Columns").Text = spec.Columns.ToString(CultureInfo.InvariantCulture);
                Box("W").Text = F(spec.Width);
                Box("H").Text = F(spec.Height);
                Box("DX").Text = F(spec.GapX);
                Box("DY").Text = F(spec.GapY);
                Box("Margin").Text = F(spec.Cut == 2 ? spec.Extension : spec.Margin);
                Box("Font").Text = F(spec.Font);
                Get<CheckBox>("Fixed").IsChecked = spec.FixedSheet;
                Box("TW").Text = F(spec.TotalW);
                Box("TH").Text = F(spec.TotalH);
                Get<ComboBox>("Cut").SelectedIndex = Math.Max(0, Math.Min(2, spec.Cut));
                Box("Pad").Text = F(spec.Padding);
                Box("Stroke").Text = F(spec.Stroke);
                Get<CheckBox>("Label").IsChecked = spec.Label;
                Get<CheckBox>("Svg").IsChecked = spec.Svg;
            }
            finally { freeze = false; }
            if (refresh) Redraw(0);
        }

        public void RefreshPreview(int desiredPage) { Redraw(desiredPage); }

        public void Stop()
        {
            if (running != null)
            {
                try { running.Cancel(); }
                catch { }
            }
        }

        public async Task<string> ExportAsync(bool silentErrors, Action<int, int> onProgress, CancellationToken externalStop)
        {
            if (Busy) throw new InvalidOperationException("流水码正在导出中，请先停止当前任务。");
            if (missingFields.Count > 0)
                throw new InvalidOperationException("请先补齐必填缺项后再导出。");
            if (job == null) Redraw(page);
            if (job == null) Build();
            return await SaveCore(silentErrors, onProgress, externalStop);
        }

        private async Task Save()
        {
            if (running != null)
            {
                running.Cancel();
                return;
            }
            if (!CanExecute)
            {
                if (missingFields.Count > 0)
                {
                    string first = missingFields.First();
                    ToggleParamPanel(true, false);
                    SetActiveParamTab(MapControlNameToTab(first));
                    var tb = Box(first);
                    if (tb != null)
                    {
                        tb.Focus();
                        UiMotion.Shake(tb);
                    }
                }
                return;
            }
            await SaveCore(false, null, CancellationToken.None);
        }

        private void SetRunButtonVisual(bool isRunning)
        {
            var btn = Get<Button>("Run");
            var collapsedBtn = Get<Button>("CollapsedExportBtn");
            var icon = Get<ContentControl>("RunIcon");
            var label = Get<TextBlock>("RunLabel");
            if (btn == null) return;

            if (isRunning)
            {
                Style danger = UiTheme.StyleOf("DangerButtonLarge");
                if (danger != null) btn.Style = danger;
                if (icon != null)
                {
                    icon.Content = UiFeedback.CreateSpinner(14, "TextOnDangerBrush", 1.8);
                    icon.Visibility = Visibility.Visible;
                }
                if (label != null) label.Text = "停止导出";
                if (collapsedBtn != null) collapsedBtn.Content = "停止导出";
            }
            else
            {
                Style primary = UiTheme.StyleOf("PrimaryButton");
                if (primary != null) btn.Style = primary;
                if (icon != null)
                {
                    icon.Content = null;
                    icon.Visibility = Visibility.Collapsed;
                }
                if (label != null) label.Text = "导出流水码";
                if (collapsedBtn != null) collapsedBtn.Content = "导出流水码";
            }
        }

        private async Task<string> SaveCore(bool silentErrors, Action<int, int> onProgress, CancellationToken externalStop)
        {
            if (running != null)
            {
                running.Cancel();
                return null;
            }
            if (job == null || missingFields.Count > 0) return null;

            Job batch = job;
            var cts = running = externalStop.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(externalStop)
                : new CancellationTokenSource();

            foreach (var n in new[] { "Inputs", "Folder", "Reset", "Advance", "SaveDefaultsBtn", "SaveDefaultsExportBtn", "Page", "Prev", "Next", "End" })
                Enable(n, false);

            SetRunButtonVisual(true);
            var bar = Get<ProgressBar>("Progress");
            if (bar != null)
            {
                bar.Maximum = batch.Pages;
                bar.Value = 0;
                bar.Visibility = Visibility.Visible;
            }
            ProgressRatio = 0.0;
            UpdateRootDisplay("正在生成…");
            NotifyStateUpdated();

            try
            {
                lastDir = await Task.Run(delegate
                {
                    return Export.Run(batch, root, delegate(int i)
                    {
                        if (i == batch.Pages || i % Math.Max(1, batch.Pages / 100) == 0)
                        {
                            ProgressRatio = batch.Pages > 0 ? (double)i / batch.Pages : 1.0;
                            View.Dispatcher.Invoke(new Action(delegate
                            {
                                if (bar != null) bar.Value = i;
                                Show("State", "已生成 " + i + " / " + batch.Pages + " 页");
                                NotifyStateUpdated();
                            }));
                            if (onProgress != null) onProgress(i, batch.Pages);
                        }
                    }, cts.Token);
                });

                ProgressRatio = 1.0;
                string doneSummary = "导出完成 · " + batch.Count + " 个 · " + batch.Boxes + " 箱 · " + batch.Pages + " 页";
                UpdateRootDisplay(doneSummary);
                RecordRecent(batch, lastDir);

                if (!silentErrors)
                {
                    string capturedDir = lastDir;
                    UiFeedback.ShowToast(
                        "流水码导出完成（" + batch.Count + " 个 · " + batch.Boxes + " 箱 · " + batch.Pages + " 页）",
                        ToastLevel.Success,
                        4200,
                        "打开目录",
                        delegate
                        {
                            if (!string.IsNullOrEmpty(capturedDir))
                            {
                                if (context != null && context.Host != null) context.Host.OpenPath(capturedDir);
                                else try { Process.Start(new ProcessStartInfo(capturedDir) { UseShellExecute = true }); } catch { }
                            }
                        },
                        window);
                }
                return lastDir;
            }
            catch (OperationCanceledException)
            {
                lastDir = null;
                UpdateRootDisplay("已停止，生成中目录为未完成批次");
                if (silentErrors) throw;
                ShowToastSafe("流水码导出已停止", ToastLevel.Warning);
                return null;
            }
            catch (Exception ex)
            {
                lastDir = null;
                UpdateRootDisplay("导出失败");
                if (silentErrors) throw;
                UiFeedback.Alert(window, "导出失败", ex.Message, ToastLevel.Error, "知道了");
                return null;
            }
            finally
            {
                running = null;
                cts.Dispose();
                if (bar != null) bar.Visibility = Visibility.Collapsed;
                SetRunButtonVisual(false);
                foreach (var n in new[] { "Inputs", "Folder", "Reset", "SaveDefaultsBtn", "SaveDefaultsExportBtn" }) Enable(n, true);
                Redraw(page);
            }
        }

        private void RecordRecent(Job batch, string outputDir)
        {
            if (context == null || context.HostV2 == null || batch == null) return;
            try
            {
                var rec = new RecentTaskRecord
                {
                    TaskId = context.TaskId,
                    PluginKey = "sn",
                    PluginName = "流水码",
                    IconGeoKey = "IconGeoSerial",
                    Title = "流水码 · " + (string.IsNullOrEmpty(batch.Model) ? batch.Name : batch.Model),
                    Subtitle = batch.Count + " 个 · " + batch.Boxes + " 箱 · " + batch.Code(0) + " – " + batch.Code(batch.Count - 1),
                    OutputDir = outputDir ?? "",
                    Parameters = CaptureDefaultsDictionary()
                };
                context.HostV2.RecordRecentTask(rec);
            }
            catch
            {
            }
        }

        public Studio(Window owner, string output)
            : this(owner, output, null, true)
        {
        }

        public Studio(ToolTaskContext taskContext)
            : this(
                taskContext != null && taskContext.Host != null ? taskContext.Host.OwnerWindow : null,
                taskContext != null ? taskContext.OutputRoot : Path.Combine(Home, "输出"),
                taskContext,
                false)
        {
        }

        private Studio(Window owner, string output, ToolTaskContext taskContext, bool legacyDefaults)
        {
            window = owner;
            context = taskContext;
            LoadCodec();
            UiTheme.EnsureLoaded();

            string baseOut = string.IsNullOrWhiteSpace(output) ? Path.Combine(Home, "输出") : output;
            root = Path.Combine(baseOut, "流水码");

            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("serial.xaml"))
                View = (UserControl)XamlReader.Load(stream);

            InitializeChromeAndControls();

            // Apply initial defaults (legacy 5.0 constructor keeps Count=2500 for Check.cs compatibility;
            // 6.0-flash ToolTaskContext uses DefaultsSnapshot with factory default Count=100)
            freeze = true;
            try
            {
                if (context != null)
                {
                    Dictionary<string, object> defaults = (context.DefaultsSnapshot != null && context.DefaultsSnapshot.Count > 0)
                        ? context.DefaultsSnapshot
                        : SettingsStore.GetFactoryPluginDefaults("sn");
                    ApplyDefaultsDictionary(defaults, false);
                }
                else if (legacyDefaults)
                {
                    Box("Count").Text = "2500";
                }
            }
            finally { freeze = false; }

            if (context != null && !string.IsNullOrWhiteSpace(context.SlotLabel))
            {
                var badge = Get<Border>("TaskSlotBadge");
                var badgeText = Get<TextBlock>("TaskSlotText");
                if (badge != null && badgeText != null)
                {
                    badgeText.Text = context.SlotLabel.Trim();
                    badge.Visibility = Visibility.Visible;
                }
            }

            UpdateRootDisplay("输出目录");
            Redraw(0);

            if (context != null && context.InitialPrefill != null)
            {
                ApplyPrefill(context.InitialPrefill);
            }
        }

        private void InitializeChromeAndControls()
        {
            // Unique per-instance RadioButton GroupNames so split-screen instances NEVER interfere!
            string previewGroup = "SerialPreview_" + instanceId;
            var mSheet = Get<RadioButton>("ModeSheet");
            var mSingle = Get<RadioButton>("ModeSingle");
            if (mSheet != null)
            {
                mSheet.GroupName = previewGroup;
                mSheet.Checked += delegate { SetPreviewMode(false); };
            }
            if (mSingle != null)
            {
                mSingle.GroupName = previewGroup;
                mSingle.Checked += delegate { SetPreviewMode(true); };
            }

            string tabGroup = "SerialTab_" + instanceId;
            var tCoding = Get<RadioButton>("TabCoding");
            var tLayout = Get<RadioButton>("TabLayout");
            var tExport = Get<RadioButton>("TabExport");
            if (tCoding != null)
            {
                tCoding.GroupName = tabGroup;
                tCoding.Checked += delegate { SetActiveParamTab("coding"); };
            }
            if (tLayout != null)
            {
                tLayout.GroupName = tabGroup;
                tLayout.Checked += delegate { SetActiveParamTab("layout"); };
            }
            if (tExport != null)
            {
                tExport.GroupName = tabGroup;
                tExport.Checked += delegate { SetActiveParamTab("export"); };
            }

            // Attach 120ms segmented slider for 整版 / 单码 (right tabs use PillTabItem directly matching 04-流水码.png)
            UiMotion.AttachSegmentedSlider(Get<Border>("PreviewModeTrack"), Get<Panel>("PreviewModePanel"));

            // Configure crisp 24x24 monochrome linear icons & accessible names
            var toggleIcon = Get<ContentControl>("ToggleParamsIcon");
            if (toggleIcon != null) toggleIcon.Content = UiTheme.BuildStrokeIcon("IconGeoPanelRight", 14, "IconDefaultBrush");
            var toggleBtn = Get<Button>("ToggleParamsBtn");
            if (toggleBtn != null)
            {
                AutomationProperties.SetName(toggleBtn, "展开或折叠参数面板");
                toggleBtn.ToolTip = UiFeedback.BuildShortcutTooltip("参数面板", null, "展开或收起右侧参数设置");
                toggleBtn.Click += delegate { ToggleParamPanel(null, true); };
            }

            var closeDrawerBtn = Get<Button>("CloseDrawerBtn");
            if (closeDrawerBtn != null)
            {
                UiTheme.ConfigureIconButton(closeDrawerBtn, "IconGeoClose", 12, "收起参数抽屉", "Esc", "IconDefaultBrush");
                closeDrawerBtn.Click += delegate { ToggleParamPanel(false, true); };
            }
            var drawerBackdrop = Get<Border>("DrawerBackdrop");
            if (drawerBackdrop != null)
            {
                drawerBackdrop.MouseLeftButtonDown += delegate { ToggleParamPanel(false, true); };
            }

            UiTheme.ConfigureIconButton(Get<Button>("ZoomOutBtn"), "IconGeoMinus", 13, "缩小预览", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(Get<Button>("ZoomInBtn"), "IconGeoPlus", 13, "放大预览", null, "IconDefaultBrush");
            Click("ZoomOutBtn", delegate { ApplyPreviewZoom(previewZoom / 1.25); });
            Click("ZoomInBtn", delegate { ApplyPreviewZoom(previewZoom * 1.25); });
            Click("ZoomResetBtn", delegate { ResetPreviewZoom(); });
            Click("ZoomFitBtn", delegate { ResetPreviewZoom(); });
            WirePreviewZoomAndPan();

            UiTheme.ConfigureIconButton(Get<Button>("Prev"), "IconGeoChevronLeft", 13, "上一页", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(Get<Button>("Next"), "IconGeoChevronRight", 13, "下一页", null, "IconDefaultBrush");
            UiTheme.ConfigureIconButton(Get<Button>("End"), "IconGeoChevronLast", 13, "跳至末页", null, "IconDefaultBrush");

            var folderIcon = Get<ContentControl>("FolderIcon");
            if (folderIcon != null) folderIcon.Content = UiTheme.BuildStrokeIcon("IconGeoFolder", 14, "IconMutedBrush");

            Click("CodingAdvancedToggle", delegate { SetCodingAdvancedExpanded(!codingAdvancedOpen); });

            SetRunButtonVisual(false);

            // Contextual inline banner host
            banner = UiFeedback.CreateBanner();
            var bannerHost = Get<Border>("BannerHost");
            if (bannerHost != null) bannerHost.Child = banner;

            SetEmptyMessage("请检查右侧参数设置", "补齐必填参数后实时生成整版与单码预览");

            // Esc closes narrow overlay drawer cleanly; Ctrl+Enter triggers export ONLY when valid
            View.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && isDrawerOverlayMode && paramPanelOpen)
                {
                    ToggleParamPanel(false, true);
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    if (CanExecute)
                    {
                        var unused = Save();
                    }
                    e.Handled = true;
                }
            };

            // Responsive pane-local overlay drawer (< 760 -> drawer, >= 790 -> restore user choice)
            View.SizeChanged += delegate(object sender, SizeChangedEventArgs e)
            {
                double w = e.NewSize.Width;
                if (w < NarrowDrawerBreakWidth && !isDrawerOverlayMode)
                {
                    isDrawerOverlayMode = true;
                    paramPanelOpen = (missingFields.Count > 0);
                    ApplyRightPanelLayout(false);
                }
                else if (w >= WideRestoreBreakWidth && isDrawerOverlayMode)
                {
                    isDrawerOverlayMode = false;
                    paramPanelOpen = userPreferredParamOpen || (missingFields.Count > 0);
                    ApplyRightPanelLayout(false);
                }
                else if (isDrawerOverlayMode)
                {
                    ApplyRightPanelLayout(false);
                }

                var topRange = Get<UIElement>("TopRangeHost");
                if (topRange != null)
                    topRange.Visibility = w < 540.0 ? Visibility.Collapsed : Visibility.Visible;

                var dieBlock = Get<TextBlock>("DieInfo");
                if (dieBlock != null)
                    dieBlock.Visibility = w < 490.0 ? Visibility.Collapsed : Visibility.Visible;

                var zoomPill = Get<UIElement>("ZoomPill");
                if (zoomPill != null)
                    zoomPill.Visibility = w < 440.0 ? Visibility.Collapsed : Visibility.Visible;
            };

            // Format dropdown (concise labels matching 04-流水码.png)
            var format = Get<ComboBox>("Format");
            if (format != null)
            {
                format.ItemsSource = new[]
                {
                    "Code 128",
                    "Code 39",
                    "Code 93",
                    "ITF",
                    "EAN-13",
                    "EAN-8",
                    "UPC-A"
                };
                format.SelectedIndex = 0;
                format.SelectionChanged += delegate { Redraw(0); };
            }

            // Text inputs wire-up (clear AI prefill sparkle once manually edited)
            for (int i = 0; i < AllInputBoxNames.Length; i++)
            {
                string fieldName = AllInputBoxNames[i];
                var tb = Box(fieldName);
                if (tb == null) continue;
                tb.TextChanged += delegate
                {
                    if (!freeze)
                    {
                        aiPrefilledFields.Remove(fieldName);
                        aiPrefillSources.Remove(fieldName);
                        if (!string.IsNullOrEmpty(Read(fieldName)))
                            missingFields.Remove(fieldName);
                        Redraw(0);
                    }
                };
            }

            var cutBox = Get<ComboBox>("Cut");
            if (cutBox != null) cutBox.SelectionChanged += delegate { Redraw(0); };

            var fixedCb = Get<CheckBox>("Fixed");
            if (fixedCb != null) fixedCb.Click += delegate { Redraw(0); };

            foreach (string n in new[] { "Label", "Svg" })
            {
                var cb = Get<CheckBox>(n);
                if (cb != null) cb.Click += delegate { Redraw(page); };
            }

            Click("Today", delegate { Box("Month").Text = DateTime.Now.ToString("yyyyMM", CultureInfo.InvariantCulture); });
            Click("Advance", delegate { AdvanceNextBatch(); });
            Click("Numeric", delegate { Defaults(true); });
            Click("Reset", delegate { Defaults(false); });
            Click("SaveDefaultsBtn", SaveCurrentAsDefaults);
            Click("SaveDefaultsExportBtn", SaveCurrentAsDefaults);
            Click("Folder", Browse);
            Click("ChooseDirExport", Browse);
            Click("Open", Launch);
            Click("Run", async delegate { await Save(); });
            Click("CollapsedExportBtn", async delegate { await Save(); });
            Click("Next", delegate { Redraw(page + 1); });
            Click("Prev", delegate { Redraw(page - 1); });
            Click("End", delegate { Redraw(int.MaxValue); });

            var pageBox = Box("Page");
            if (pageBox != null)
            {
                pageBox.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.Key == Key.Enter)
                    {
                        Jump();
                        e.Handled = true;
                    }
                };
                pageBox.LostKeyboardFocus += delegate { Jump(); };
            }
        }

        private static bool ready;
        public static void LoadCodec()
        {
            if (ready) return;
            ready = true;
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
            {
                if (new AssemblyName(e.Name).Name != "zxing") return null;
                using (var data = Assembly.GetExecutingAssembly().GetManifestResourceStream("zxing.dll"))
                using (var ms = new MemoryStream())
                {
                    data.CopyTo(ms);
                    return Assembly.Load(ms.ToArray());
                }
            };
        }
    }

    /// <summary>
    /// 6.0-Flash Multi-Instance Task Session for Serial Barcode Tool.
    /// Completely isolates parameters, preview, first/last range, output folder, progress & cancellation per tab.
    /// </summary>
    public sealed class SerialTaskSession : ToolTaskSessionBase
    {
        private readonly Studio _studio;

        public Studio Studio { get { return _studio; } }
        public override FrameworkElement View { get { return _studio.View; } }
        public override bool IsBusy { get { return _studio.Busy; } }

        public SerialTaskSession(ToolTaskContext context)
            : base(context, context != null ? context.MakeTabTitle("流水码") : "流水码", HelpTopicIds.Serial)
        {
            _studio = new Studio(context);
            _studio.StateUpdated += SyncFromStudio;
            SyncFromStudio();
        }

        private void SyncFromStudio()
        {
            Job cur = _studio.Current;
            if (_studio.Busy)
            {
                RunState = TaskRunState.Running;
                Progress = _studio.ProgressRatio;
                StatusText = string.IsNullOrEmpty(_studio.LastStatus) ? "生成中…" : _studio.LastStatus;
            }
            else if (cur == null)
            {
                RunState = TaskRunState.Error;
                Progress = 0.0;
                StatusText = _studio.MissingFields.Count > 0 ? "待补齐缺项" : "参数有误";
            }
            else
            {
                RunState = !string.IsNullOrEmpty(_studio.LastOutputDir) ? TaskRunState.Completed : TaskRunState.Idle;
                Progress = !string.IsNullOrEmpty(_studio.LastOutputDir) ? 1.0 : 0.0;
                StatusText = cur.Count + " 个 · " + cur.Boxes + " 箱 · " + cur.Pages + " 页";
                Subtitle = cur.Code(0) + " – " + cur.Code(cur.Count - 1);
            }
            if (!string.IsNullOrEmpty(_studio.LastOutputDir))
                LastOutputDir = _studio.LastOutputDir;
            RaiseStateChanged();
        }

        protected override void OnOutputRootChanged(string newRoot)
        {
            if (_studio != null && !string.IsNullOrWhiteSpace(newRoot))
                _studio.OutputRoot = Path.Combine(newRoot, "流水码");
        }

        public override ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            ToolPrefillResult res = _studio.ApplyPrefill(payload);
            SyncFromStudio();
            return res;
        }

        public override Dictionary<string, object> CaptureAsDefaults()
        {
            return _studio.CaptureDefaultsDictionary();
        }

        public override void ApplyDefaults(Dictionary<string, object> defaults)
        {
            base.ApplyDefaults(defaults);
            _studio.ApplyDefaultsDictionary(defaults, true);
        }

        public override TaskStateSnapshot GetSnapshot()
        {
            TaskStateSnapshot snap = base.GetSnapshot();
            snap.CanExecute = _studio.CanExecute;
            snap.MissingFields = new List<string>(_studio.MissingFields);
            snap.OutputRoot = _studio.OutputRoot;
            snap.LastOutputDir = _studio.LastOutputDir ?? "";

            Job j = _studio.Current;
            if (j != null)
            {
                snap.CustomData["firstCode"] = j.Code(0);
                snap.CustomData["lastCode"] = j.Code(j.Count - 1);
                snap.CustomData["count"] = j.Count;
                snap.CustomData["start"] = j.Start;
                snap.CustomData["perBox"] = j.PerBox;
                snap.CustomData["boxes"] = j.Boxes;
                snap.CustomData["pages"] = j.Pages;
                snap.CustomData["currentPage"] = _studio.CurrentPage + 1;
                snap.CustomData["currentPageQuantity"] = _studio.CurrentPageQuantity;
                snap.CustomData["cols"] = j.Cols;
                snap.CustomData["rows"] = j.Rows;
                snap.CustomData["perBoxPages"] = j.PerBoxPages;
            }
            snap.CustomData["previewMode"] = _studio.IsSingleCodeView ? "single" : "sheet";
            snap.CustomData["zoom"] = Math.Round(_studio.PreviewZoom, 2);
            snap.CustomData["activeParamTab"] = _studio.ActiveParamTab;
            snap.CustomData["paramPanelOpen"] = _studio.IsParamPanelOpen;
            return snap;
        }

        public override AiToolResult ExecuteAiCommand(string toolName, Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(toolName)) return null;
            string cmd = toolName.Trim().ToLowerInvariant();
            Dispatcher d = _studio.View != null ? _studio.View.Dispatcher : null;
            Func<Func<AiToolResult>, AiToolResult> onUi = delegate(Func<AiToolResult> fn)
            {
                if (d == null || d.CheckAccess()) return fn();
                return d.Invoke(fn);
            };

            if (cmd == "serial_configure")
            {
                return onUi(delegate
                {
                    if (args != null)
                    {
                        object numObj;
                        bool numDef;
                        if (args.TryGetValue("numericDefaults", out numObj) && OutputPathGuard.TryConvertBool(numObj, out numDef) && numDef)
                            _studio.LoadDefaults(true);
                        ToolPrefillPayload pre = new ToolPrefillPayload { PluginKey = "sn", Parameters = OutputPathGuard.CloneDictionary(args) };
                        foreach (string k in pre.Parameters.Keys) pre.PrefilledFields.Add(k);
                        _studio.ApplyPrefill(pre);
                    }
                    try
                    {
                        Job verified = _studio.BuildSpec();
                        AiToolResult ok = AiToolResult.Ok("已更新流水码参数：" + verified.Name + " · " + verified.Count + " 个 · " + verified.Boxes + " 箱 · " + verified.Pages + " 页（首码 " + verified.Code(0) + "）。", BuildJobData(verified));
                        ok.TargetTaskId = TaskId;
                        ok.NavigateKey = "sn";
                        return ok;
                    }
                    catch (Exception ex)
                    {
                        AiToolResult fail = AiToolResult.Fail("参数已填入面板，但校验未通过：" + ex.Message);
                        fail.TargetTaskId = TaskId;
                        fail.NavigateKey = "sn";
                        return fail;
                    }
                });
            }

            if (cmd == "serial_inspect_spec")
            {
                return onUi(delegate
                {
                    try
                    {
                        Job verified = _studio.BuildSpec();
                        AiToolResult ok = AiToolResult.Ok(
                            verified.Name + " · 共 " + verified.Count + " 个（" + verified.Code(0) + " – " + verified.Code(verified.Count - 1) + "）· " + verified.Boxes + " 箱 · " + verified.Pages + " 页",
                            BuildJobData(verified));
                        ok.TargetTaskId = TaskId;
                        ok.NavigateKey = "sn";
                        return ok;
                    }
                    catch (Exception ex)
                    {
                        AiToolResult fail = AiToolResult.Fail("当前规格校验未通过：" + ex.Message);
                        fail.TargetTaskId = TaskId;
                        return fail;
                    }
                });
            }

            if (cmd == "serial_next_batch")
            {
                return onUi(delegate
                {
                    if (!_studio.AdvanceNextBatch() || _studio.Current == null)
                        return AiToolResult.Fail("当前无法续接下一批，请先检查流水码参数。");
                    Job cur = _studio.Current;
                    AiToolResult ok = AiToolResult.Ok("已续接下一批：" + cur.Code(0) + " – " + cur.Code(cur.Count - 1) + "（共 " + cur.Count + " 个）。", BuildJobData(cur));
                    ok.TargetTaskId = TaskId;
                    ok.NavigateKey = "sn";
                    return ok;
                });
            }

            if (cmd == "serial_run_export")
            {
                Job spec = null;
                string err = null;
                onUi(delegate
                {
                    try { spec = _studio.BuildSpec(); }
                    catch (Exception ex) { err = ex.Message; }
                    return null;
                });
                if (err != null) return AiToolResult.Fail("导出已阻止，参数校验未通过：" + err);

                Task<string> task;
                if (d == null || d.CheckAccess())
                {
                    task = _studio.ExportAsync(true, delegate(int done, int total)
                    {
                        if (progress != null) progress("正在生成 " + done + " / " + total + " 页");
                    }, ct);
                    if (!task.IsCompleted && d != null)
                    {
                        var frame = new DispatcherFrame();
                        task.ContinueWith(delegate { frame.Continue = false; });
                        Dispatcher.PushFrame(frame);
                    }
                }
                else
                {
                    task = d.Invoke(new Func<Task<string>>(delegate
                    {
                        return _studio.ExportAsync(true, delegate(int done, int total)
                        {
                            if (progress != null) progress("正在生成 " + done + " / " + total + " 页");
                        }, ct);
                    }));
                    task.Wait(ct);
                }

                string outDir = task.GetAwaiter().GetResult();
                AiToolResult res = AiToolResult.Ok("导出成功：" + spec.Count + " 个条码 · " + spec.Boxes + " 箱 · " + spec.Pages + " 页。", BuildJobData(spec));
                res.OutputFolder = outDir ?? "";
                res.TargetTaskId = TaskId;
                res.NavigateKey = "sn";
                return res;
            }

            return null;
        }

        private Dictionary<string, object> BuildJobData(Job j)
        {
            var d = new Dictionary<string, object>();
            d["valid"] = j != null;
            if (j == null) return d;
            d["format"] = j.Format;
            d["formatName"] = j.Name;
            d["model"] = j.Model;
            d["month"] = j.Month;
            d["color"] = j.Color;
            d["start"] = j.Start;
            d["count"] = j.Count;
            d["digits"] = j.Digits;
            d["perBox"] = j.PerBox;
            d["columns"] = j.Columns;
            d["firstCode"] = j.Code(0);
            d["lastCode"] = j.Code(j.Count - 1);
            d["boxes"] = j.Boxes;
            d["pages"] = j.Pages;
            d["cols"] = j.Cols;
            d["rows"] = j.Rows;
            d["outputRoot"] = _studio.OutputRoot ?? "";
            d["lastOutputDir"] = _studio.LastOutputDir ?? "";
            return d;
        }

        public override void CancelWork()
        {
            base.CancelWork();
            _studio.Stop();
            SyncFromStudio();
        }

        protected override void DisposeManaged()
        {
            _studio.Stop();
            _studio.StateUpdated -= SyncFromStudio;
        }
    }
}
