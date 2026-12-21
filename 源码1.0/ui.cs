using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using Toolbox.Core;
using Toolbox.Extractor;

class Item : INotifyPropertyChanged
{
    public Dictionary<int, Selection> Regions = new Dictionary<int, Selection>();
    public int Style = -1, LogoStyle;

    public string Summary
    {
        get
        {
            return Status + (Style < 0 ? "" : " · " + new[] { "自动", "黑底", "透黑", "透白", "白底" }[Style]);
        }
    }

    public string File { get; set; }
    public string Label { get; set; }

    public string FileName
    {
        get
        {
            if (!string.IsNullOrEmpty(File))
                return Path.GetFileName(File);
            return Label ?? "";
        }
    }

    public string Status { get; private set; }
    public string Tint { get; private set; }
    public event PropertyChangedEventHandler PropertyChanged;

    public void Set(string s)
    {
        Status = s;
        if (s == "已完成") Tint = GetThemeHex("SuccessBrush", "#0D9468");
        else if (s != null && s.StartsWith("无键位")) Tint = GetThemeHex("WarningBrush", "#C9730A");
        else if (s == "异常" || s == "读取失败") Tint = GetThemeHex("DangerBrush", "#DC3F45");
        else if (s == "正在导出") Tint = GetThemeHex("AccentBrush", "#3B5BDB");
        else Tint = GetThemeHex("TextSecondaryBrush", "#4F5A70");
        if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(""));
    }

    public void RefreshTint()
    {
        Set(Status ?? "待导出");
    }

    static string GetThemeHex(string key, string fallback)
    {
        try
        {
            SolidColorBrush b = UiTheme.Brush(key);
            if (b != null) return string.Format("#{0:X2}{1:X2}{2:X2}", b.Color.R, b.Color.G, b.Color.B);
        }
        catch { }
        return fallback;
    }
}

class Plan
{
    public BitmapSource Original;
    public bool Proof, Template;
    public int Number;
    public string Type;
    public System.Drawing.RectangleF PageRect;
    public Rect Size, LogoSize;
    public List<Geometry> Keys, Logo;
    public Func<Art> Restore;
    public List<Geometry> Hits;
    public Cut[] Cuts;
    public bool[] Brands;

    public static List<Geometry> Convert(Art art, bool single = false)
    {
        var result = new List<Geometry>();
        StreamGeometry g = null;
        StreamGeometryContext ctx = null;
        foreach (var path in art.Shapes)
        {
            if (ctx == null)
            {
                g = new StreamGeometry { FillRule = art.Separate && path.FillMode == FillMode.Winding ? FillRule.Nonzero : FillRule.EvenOdd };
                ctx = g.Open();
            }
            var pts = path.PathPoints.Select(p => new Point(p.X, p.Y)).ToArray();
            var types = path.PathTypes;
            for (int i = 0; i < pts.Length; i++)
            {
                int k = types[i] & 7;
                if (k == 0) ctx.BeginFigure(pts[i], true, true);
                else if (k == 1) ctx.LineTo(pts[i], single, false);
                else if (k == 3) { ctx.BezierTo(pts[i], pts[i + 1], pts[i + 2], single, false); i += 2; }
            }
            if (art.Separate || single) { ctx.Close(); g.Freeze(); result.Add(g); ctx = null; }
        }
        if (ctx != null) { ctx.Close(); g.Freeze(); result.Add(g); }
        return result;
    }

    public static Plan Read(Art a, int n, Cut[][] steps, Func<Art> restore = null)
    {
        if (restore == null) restore = a.Snapshot();
        if (steps != null && steps.Length > 0) a.Exclude(steps);
        var p = new Plan
        {
            PageRect = a.Bounds,
            Proof = a.Proof != null,
            Template = !a.Separate || a.Mode.StartsWith("填充曲线"),
            Number = n,
            Type = a.Mode,
            Size = new Rect(0, 0, a.Bounds.Width, a.Bounds.Height)
        };
        p.Restore = restore;
        p.Hits = Convert(a, true);
        p.Cuts = a.Shapes.Select((g, i) => new Cut(a.SourceIds == null ? i : a.SourceIds[i], g.GetBounds(), a.Bounds)).ToArray();
        p.Brands = Enumerable.Range(0, a.Count).Select(i => a.Proof == null && a.Brand(i)).ToArray();
        a.Split();
        p.Keys = a.Separate ? p.Hits.Where((g, i) => !p.Brands[i]).ToList() : Convert(a);
        if (a.Logo != null)
        {
            var r = a.Logo.Bounds;
            p.LogoSize = new Rect(r.X, r.Y, r.Width, r.Height);
            p.Logo = Convert(a.Logo);
        }
        return p;
    }

    public DrawingImage Draw(bool logo, bool split, bool light)
    {
        var dg = new DrawingGroup();
        var r = logo ? LogoSize : Size;
        using (var dc = dg.Open())
        {
            var color = light ? Brushes.Black : Brushes.White;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, r.Width, r.Height));
            if (!logo) foreach (var g in Keys) dc.DrawGeometry(color, null, g);
            if (Logo != null && (logo || (!Proof && !split)))
            {
                if (!logo) dc.PushTransform(new TranslateTransform(LogoSize.X, LogoSize.Y));
                foreach (var g in Logo) dc.DrawGeometry(color, null, g);
                if (!logo) dc.Pop();
            }
        }
        dg.Freeze();
        return new DrawingImage(dg);
    }
}

partial class Studio
{
    public Window win;
    internal int ticket;
    private ExtractorView _activeExtractor;
    private string _fallbackRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出");
    private readonly ObservableCollection<Item> _emptyItems = new ObservableCollection<Item>();
    private readonly List<Plan> _emptyPlans = new List<Plan>();

    /// <summary>
    /// Currently active ExtractorView mounted in the active tab / focused split pane.
    /// Registered by the shell (workspace.cs / TabSplitHost) whenever an Extractor task is activated.
    /// </summary>
    public ExtractorView ActiveExtractor
    {
        get { return ResolveActiveExtractor(); }
    }

    public ExtractorSession ActiveExtractorSession
    {
        get
        {
            ExtractorView v = ResolveActiveExtractor();
            return v != null ? v.Session : null;
        }
    }

    public void SetActiveExtractor(ExtractorView view)
    {
        _activeExtractor = view;
    }

    public void SetActiveExtractorSession(ExtractorSession session)
    {
        _activeExtractor = session != null ? session.ExtractorView : null;
    }

    private ExtractorView ResolveActiveExtractor()
    {
        if (_activeExtractor != null)
            return _activeExtractor;

        if (pluginManager != null)
        {
            ExtractorSession recent = pluginManager.GetMostRecentSession("art") as ExtractorSession;
            if (recent != null)
            {
                _activeExtractor = recent.ExtractorView;
                return _activeExtractor;
            }
        }
        return null;
    }

    private ExtractorView EnsureActiveExtractor()
    {
        ExtractorView view = ResolveActiveExtractor();
        if (view != null)
            return view;

        IPluginHostV2 hostV2 = pluginHost as IPluginHostV2;
        if (hostV2 != null)
        {
            ExtractorSession created = hostV2.OpenOrFocusTool("art") as ExtractorSession;
            if (created != null)
            {
                _activeExtractor = created.ExtractorView;
                return _activeExtractor;
            }
        }

        ExtractorSession fallback = new ExtractorSession(pluginHost, settings, _fallbackRoot, null);
        _activeExtractor = fallback.ExtractorView;
        return _activeExtractor;
    }

    public T Get<T>(string n) where T : class
    {
        if (win != null)
        {
            object found = win.FindName(n);
            if (found is T) return (T)found;
        }
        ExtractorView active = ResolveActiveExtractor();
        if (active != null)
            return active.Get<T>(n);
        return null;
    }

    TextBlock T(string n) { return Get<TextBlock>(n); }
    Button B(string n) { return Get<Button>(n); }
    bool On(string n) { ToggleButton tb = Get<ToggleButton>(n); return tb != null && tb.IsChecked == true; }
    int Index(string n) { ComboBox cb = Get<ComboBox>(n); return cb != null ? cb.SelectedIndex : 0; }
    void Show(string n, bool v) { UIElement el = Get<UIElement>(n); if (el != null) el.Visibility = v ? Visibility.Visible : Visibility.Collapsed; }
    void Enable(string n, bool v) { UIElement el = Get<UIElement>(n); if (el != null) el.IsEnabled = v; }
    void Click(string n, Action action) { Button b = B(n); if (b != null) b.Click += delegate { action(); }; }
    static Brush BrushOf(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }

    // ==================== Isolated Per-Session Compatibility Bridges (Check.cs / Legacy Host) ====================

    internal ObservableCollection<Item> items
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.Items : _emptyItems;
        }
    }

    public List<Plan> plans
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.Plans : _emptyPlans;
        }
    }

    internal int index
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.PageIndex : 0;
        }
        set
        {
            ExtractorSession s = ActiveExtractorSession;
            if (s != null) s.PageIndex = value;
        }
    }

    internal double zoom
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.ZoomLevel : 1.0;
        }
    }

    internal Batch busy
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.ActiveBatch : null;
        }
    }

    internal string root
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            if (s != null && !string.IsNullOrWhiteSpace(s.OutputRoot))
                return s.OutputRoot;
            return _fallbackRoot;
        }
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            _fallbackRoot = value.Trim();
            ExtractorSession s = ActiveExtractorSession;
            if (s != null) s.SetOutputRoot(_fallbackRoot);
        }
    }

    internal string lastDir
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.LastOutputDir : null;
        }
    }

    internal ListBox Queue
    {
        get
        {
            ExtractorView v = ResolveActiveExtractor();
            return v != null ? v.QueueList : null;
        }
    }

    internal Image Scene
    {
        get
        {
            ExtractorView v = ResolveActiveExtractor();
            return v != null ? v.SceneImage : null;
        }
    }

    internal void Launch(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
                Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            UiFeedback.Alert(win, "打开失败", ex.Message, ToastLevel.Error, "知道了");
        }
    }

    public void Add(string[] paths)
    {
        EnsureActiveExtractor().AddFiles(paths);
    }

    internal void Update()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.UpdateQueueUi();
    }

    internal void RefreshQueueThemeColors()
    {
        if (pluginManager != null)
        {
            IList<IToolTaskSession> sessionsList = pluginManager.GetSessionsByPlugin("art");
            for (int i = 0; i < sessionsList.Count; i++)
            {
                ExtractorSession s = sessionsList[i] as ExtractorSession;
                if (s != null)
                {
                    for (int j = 0; j < s.Items.Count; j++)
                        s.Items[j].RefreshTint();
                }
            }
        }
        ExtractorView active = ResolveActiveExtractor();
        if (active != null) active.RefreshQueueThemeColors();
    }

    internal int ArtItemCount
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? s.ItemCount : 0;
        }
    }

    internal bool ArtBusy
    {
        get
        {
            if (pluginManager != null)
            {
                IList<IToolTaskSession> list = pluginManager.GetSessionsByPlugin("art");
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].IsBusy) return true;
                }
            }
            ExtractorSession s = ActiveExtractorSession;
            return s != null && s.IsBusy;
        }
    }

    internal string ArtOutputRoot
    {
        get { return root; }
        set { root = value; }
    }

    internal string ArtLastOutputDir
    {
        get { return lastDir; }
    }

    internal void ArtClearQueue()
    {
        EnsureActiveExtractor().Session.ClearQueue();
    }

    internal void ArtConfigure(
        int? pageScope,
        int? scale,
        int? defaultInkStyle,
        bool? splitLogo,
        bool? smooth,
        bool? folders,
        bool? positions,
        string outputRoot)
    {
        EnsureActiveExtractor().Session.Configure(
            pageScope, scale, defaultInkStyle, splitLogo, smooth, folders, positions, outputRoot);
    }

    internal Dictionary<string, object> ArtInspectQueue()
    {
        return EnsureActiveExtractor().Session.InspectQueue();
    }

    internal void ArtStop()
    {
        ExtractorSession s = ActiveExtractorSession;
        if (s != null) s.CancelWork();
    }

    internal Task<Dictionary<string, object>> ArtRunExportAsync(Action<string> progress, CancellationToken ct)
    {
        return EnsureActiveExtractor().Session.RunExportAsync(progress, ct, true);
    }

    public async Task Run()
    {
        ExtractorView v = EnsureActiveExtractor();
        if (v.Session.IsBusy || v.Session.ItemCount == 0)
            return;
        await v.Session.RunExportAsync(null, CancellationToken.None, false);
    }

    internal Dictionary<string, object> ProofGetResultSnapshot()
    {
        return proof == null ? null : proof.GetResultSnapshot();
    }

    internal async Task<Dictionary<string, object>> ProofRunCompareAsync(Action<string> progress, CancellationToken ct)
    {
        if (proof == null) throw new InvalidOperationException("包装校验模块尚未初始化。");
        var job = await proof.RunAsync(progress, true, ct);
        return proof.GetResultSnapshot(job);
    }
}
