using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using DrawingImaging = System.Drawing.Imaging;
using DrawingText = System.Drawing.Text;
using Toolbox.Core;

namespace Toolbox.Dieline
{
    public sealed class DielineSession : ToolTaskSessionBase
    {
        private readonly List<string> _missingFields = new List<string>();
        private readonly List<string> _prefilledFields = new List<string>();
        private readonly HashSet<string> _explicitParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _lastIgnoredParams = new List<string>();
        private readonly List<string> _lastIgnoredParamDetails = new List<string>();
        private readonly List<string> _lastAdaptedParams = new List<string>();
        private readonly DielineUserLibrary _userLibrary;
        private bool _isPristineDefault = true;

        private DielineView _view;
        private DielineSpec _spec;
        private DielineDesign _design;
        private DielineNet _net;
        private DielineCheckReport _checkReport;
        private string _lastError = "";

        private int _activePartIndex = -1; // -1 = all parts
        private double _zoom = 1.0;
        private Vector _pan = new Vector(0, 0);
        private bool _showDimensions = true;
        private bool _showPartLabels = true;
        private bool _showCutLayer = true;
        private bool _showCreaseLayer = true;
        private bool _showPerfLayer = true;
        private bool _showGlueLayer = true;
        private bool _showReverseCreaseLayer = true;
        private bool _keepDimensionsOnSwitch;
        private string _activeHighlightParamKey = "";
        private List<string> _pulseHighlightKeys = new List<string>();
        private DateTime _pulseHighlightUntilUtc = DateTime.MinValue;
        private bool _isDirty;
        private bool _isParamsPanelOpen = true;
        private bool _isLibraryOpen;
        private string _activeSegment = "params"; // box | params | craft | export

        private bool _exportSvg = true;
        private bool _exportDxf = true;
        private bool _exportPdf = true;
        private bool _exportCheckSvg = true;
        private bool _exportWorkOrder = true;
        private int _exportFormatIndex = 0; // 0=All, 1=SVG, 2=DXF, 3=PDF

        private string _librarySearchQuery = "";
        private string _libraryCategory = "";
        private string _libraryScope = "all"; // all | favorites | recent | templates
        private string _prefillSummary = "";
        private string _lastExportSummary = "";

        public event Action ModelChanged;
        public event Action LibraryRequested;
        public event Action HighlightChanged;

        public DielineUserLibrary UserLibrary { get { return _userLibrary; } }
        public DielineSpec Spec { get { return _spec; } }
        public DielineDesign Design { get { return _design; } }
        public DielineNet Net { get { return _net; } }
        public DielineCheckReport CheckReport { get { return _checkReport; } }
        public string LastError { get { return _lastError ?? ""; } }
        public bool IsValid { get { return _net != null && string.IsNullOrEmpty(_lastError); } }

        public int ActivePartIndex
        {
            get { return _activePartIndex; }
            set
            {
                int count = _net != null ? _net.Parts.Count : 0;
                int clamped = value;
                if (clamped < -1 || clamped >= count)
                    clamped = -1;
                if (_activePartIndex != clamped)
                {
                    _activePartIndex = clamped;
                    RaiseModelChanged();
                }
            }
        }

        public double Zoom
        {
            get { return _zoom; }
            set { _zoom = Math.Max(0.25, Math.Min(24.0, value)); }
        }

        public Vector Pan
        {
            get { return _pan; }
            set { _pan = value; }
        }

        public bool ShowDimensions
        {
            get { return _showDimensions; }
            set
            {
                if (_showDimensions != value)
                {
                    _showDimensions = value;
                    RaiseModelChanged();
                }
            }
        }

        public bool ShowPartLabels
        {
            get { return _showPartLabels; }
            set
            {
                if (_showPartLabels != value)
                {
                    _showPartLabels = value;
                    RaiseModelChanged();
                }
            }
        }

        public string ActiveHighlightParamKey
        {
            get { return _activeHighlightParamKey ?? ""; }
            set
            {
                string next = value ?? "";
                if (!string.Equals(_activeHighlightParamKey, next, StringComparison.OrdinalIgnoreCase))
                {
                    _activeHighlightParamKey = next;
                    RaiseHighlightChanged();
                }
            }
        }

        public IList<string> GetEffectiveHighlightKeys()
        {
            List<string> keys = new List<string>();
            if (!string.IsNullOrWhiteSpace(_activeHighlightParamKey))
                keys.Add(_activeHighlightParamKey.Trim());
            if (_pulseHighlightKeys.Count > 0 && DateTime.UtcNow <= _pulseHighlightUntilUtc)
            {
                for (int i = 0; i < _pulseHighlightKeys.Count; i++)
                {
                    string k = _pulseHighlightKeys[i];
                    if (!string.IsNullOrWhiteSpace(k) && !keys.Any(x => string.Equals(x, k, StringComparison.OrdinalIgnoreCase)))
                        keys.Add(k);
                }
            }
            return keys;
        }

        public void HighlightParamsTemporarily(IEnumerable<string> paramKeys, int durationMs = 3500)
        {
            _pulseHighlightKeys.Clear();
            if (paramKeys != null)
            {
                List<string> filtered = new List<string>();
                foreach (string k in paramKeys)
                {
                    if (!string.IsNullOrWhiteSpace(k)
                        && !string.Equals(k, "box", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(k, "Basis", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(k, "Board", StringComparison.OrdinalIgnoreCase)
                        && !filtered.Any(x => string.Equals(x, k.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        filtered.Add(k.Trim());
                    }
                }
                // Only pulse when 1..4 specific parameters were changed (avoid lighting up the whole net on initial bulk generate!)
                if (filtered.Count > 0 && filtered.Count <= 4)
                {
                    _pulseHighlightKeys.AddRange(filtered);
                }
            }
            if (_pulseHighlightKeys.Count > 0)
            {
                _pulseHighlightUntilUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(500, durationMs));
                if (_view != null)
                    RunOnUi(delegate { _view.StartHighlightPulseTimer(Math.Max(500, durationMs)); });
            }
            else
            {
                _pulseHighlightUntilUtc = DateTime.MinValue;
            }
            RaiseHighlightChanged();
        }

        internal void ClearExpiredPulseHighlights()
        {
            if (_pulseHighlightKeys.Count > 0 && DateTime.UtcNow > _pulseHighlightUntilUtc)
            {
                _pulseHighlightKeys.Clear();
                _pulseHighlightUntilUtc = DateTime.MinValue;
                RaiseHighlightChanged();
            }
        }

        public bool ShowCutLayer
        {
            get { return _showCutLayer; }
            set { if (_showCutLayer != value) { _showCutLayer = value; RaiseModelChanged(); } }
        }

        public bool ShowCreaseLayer
        {
            get { return _showCreaseLayer; }
            set { if (_showCreaseLayer != value) { _showCreaseLayer = value; RaiseModelChanged(); } }
        }

        public bool ShowPerfLayer
        {
            get { return _showPerfLayer; }
            set { if (_showPerfLayer != value) { _showPerfLayer = value; RaiseModelChanged(); } }
        }

        public bool ShowGlueLayer
        {
            get { return _showGlueLayer; }
            set { if (_showGlueLayer != value) { _showGlueLayer = value; RaiseModelChanged(); } }
        }

        public bool ShowReverseCreaseLayer
        {
            get { return _showReverseCreaseLayer; }
            set { if (_showReverseCreaseLayer != value) { _showReverseCreaseLayer = value; RaiseModelChanged(); } }
        }

        public bool KeepDimensionsOnSwitch
        {
            get { return _keepDimensionsOnSwitch; }
            set { _keepDimensionsOnSwitch = value; }
        }

        public bool IsDirty
        {
            get { return _isDirty; }
            internal set { _isDirty = value; }
        }

        public bool IsParamsPanelOpen
        {
            get { return _isParamsPanelOpen; }
            internal set { _isParamsPanelOpen = value; }
        }

        public bool IsLibraryOpen
        {
            get { return _isLibraryOpen; }
            internal set { _isLibraryOpen = value; }
        }

        public string ActiveSegment
        {
            get { return _activeSegment ?? "params"; }
            internal set { _activeSegment = string.IsNullOrEmpty(value) ? "params" : value; }
        }

        public bool ExportSvg { get { return _exportSvg; } set { _exportSvg = value; SyncExportFormatIndex(); } }
        public bool ExportDxf { get { return _exportDxf; } set { _exportDxf = value; SyncExportFormatIndex(); } }
        public bool ExportPdf { get { return _exportPdf; } set { _exportPdf = value; SyncExportFormatIndex(); } }
        public bool ExportCheckSvg { get { return _exportCheckSvg; } set { _exportCheckSvg = value; } }
        public bool ExportWorkOrder { get { return _exportWorkOrder; } set { _exportWorkOrder = value; } }

        public int ExportFormatIndex
        {
            get { return _exportFormatIndex; }
            set
            {
                int clamped = Math.Max(0, Math.Min(3, value));
                _exportFormatIndex = clamped;
                _exportSvg = (clamped == 0 || clamped == 1);
                _exportDxf = (clamped == 0 || clamped == 2);
                _exportPdf = (clamped == 0 || clamped == 3);
            }
        }

        public string LibrarySearchQuery { get { return _librarySearchQuery ?? ""; } internal set { _librarySearchQuery = value ?? ""; } }
        public string LibraryCategory { get { return _libraryCategory ?? ""; } internal set { _libraryCategory = value ?? ""; } }
        public string LibraryScope { get { return _libraryScope ?? "all"; } internal set { _libraryScope = string.IsNullOrEmpty(value) ? "all" : value; } }

        public string PrefillSummary { get { return _prefillSummary ?? ""; } internal set { _prefillSummary = value ?? ""; } }
        public string LastExportSummary { get { return _lastExportSummary ?? ""; } internal set { _lastExportSummary = value ?? ""; } }
        public IList<string> MissingFields { get { return _missingFields; } }
        public IList<string> PrefilledFields { get { return _prefilledFields; } }
        public bool IsPristineDefault { get { return _isPristineDefault; } }
        public IList<string> LastIgnoredParams { get { return _lastIgnoredParams; } }
        public IList<string> LastAdaptedParams { get { return _lastAdaptedParams; } }

        internal IPluginHost Host { get { return Context.Host; } }
        internal IPluginHostV2 HostV2 { get { return Context.HostV2; } }
        internal SettingsStore Settings { get { return Context.Settings ?? (Context.Host != null ? Context.Host.GetSettings() as SettingsStore : null); } }
        internal ToolTaskContext TaskContext { get { return Context; } }

        public DielineView DielineView
        {
            get { return EnsureView(); }
        }

        public override FrameworkElement View
        {
            get { return EnsureView(); }
        }

        public DielineSession(ToolTaskContext context)
            : this(context, null)
        {
        }

        public DielineSession(ToolTaskContext context, DielineUserLibrary userLibrary)
            : base(
                context,
                !string.IsNullOrWhiteSpace(context != null ? context.Title : null)
                    ? context.Title
                    : (context != null ? context.MakeTabTitle("包装刀线") : "包装刀线"),
                "dieline")
        {
            _userLibrary = userLibrary ?? DielineUserLibrary.Default;

            if (string.IsNullOrWhiteSpace(OutputRoot))
            {
                OutputRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "提效工具箱输出");
            }

            _design = DielineCatalog.Get(1);
            _spec = _design.CreateSample();

            ApplyDefaultsInternal(context.DefaultsSnapshot, false);
            RebuildGeometry(false);

            if (context.InitialPrefill != null)
            {
                ApplyPrefill(context.InitialPrefill);
            }
        }

        public DielineSession(IPluginHost host, SettingsStore settings, string outputRoot = null, Dictionary<string, object> defaults = null)
            : this(new ToolTaskContext(
                "dieline",
                host,
                settings,
                outputRoot,
                defaults ?? (settings != null ? settings.GetPluginDefaults("dieline") : BuildFactoryDefaults()),
                null))
        {
        }

        public static Dictionary<string, object> BuildFactoryDefaults()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            d["material"] = "厚卡";
            d["board"] = 0.5;
            d["basis"] = 0;
            d["enableRelief"] = true;
            d["reliefGap"] = 0.0;
            d["slotWidth"] = 0.0;
            d["enableReverseCrease"] = false;
            d["exportSvg"] = true;
            d["exportDxf"] = true;
            d["exportPdf"] = true;
            d["exportWorkOrder"] = true;
            d["exportCheckSvg"] = true;
            d["showDimensions"] = true;
            d["keepDimensionsOnSwitch"] = false;
            return d;
        }

        internal DielineView EnsureView()
        {
            if (_view == null)
            {
                _view = new DielineView(this);
            }
            return _view;
        }

        protected override void OnOutputRootChanged(string newRoot)
        {
            LastOutputDir = "";
            if (_view != null)
            {
                RunOnUi(delegate { _view.SyncOutputDirUi(); });
            }
        }

        public void SetOutputRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            OutputRoot = path.Trim();
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0 || IsBusy)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
                    continue;
                if (string.Equals(Path.GetExtension(p), ".json", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (!string.IsNullOrWhiteSpace(p)
                    && File.Exists(p)
                    && string.Equals(Path.GetExtension(p), ".json", StringComparison.OrdinalIgnoreCase))
                {
                    RunOnUi(delegate
                    {
                        try
                        {
                            LoadSpecFromJsonFile(p);
                            NotifyToast("已载入刀线参数：" + Path.GetFileName(p), ToastLevel.Success);
                        }
                        catch (Exception ex)
                        {
                            NotifyToast("参数载入失败：" + ex.Message, ToastLevel.Error);
                        }
                    });
                    return;
                }
            }
        }

        public void SelectBox(int boxId, bool? keepDimensionsOverride = null, bool recordRecent = true)
        {
            DielineDesign target = DielineCatalog.Get(boxId);
            DielineSpec next = target.CreateSample();
            bool keep = keepDimensionsOverride.HasValue ? keepDimensionsOverride.Value : _keepDimensionsOnSwitch;
            if (keep && _spec != null)
            {
                next.L = _spec.L;
                next.W = _spec.W;
                if (target.SupportsHeight && _design != null && _design.SupportsHeight)
                    next.H = _spec.H;
                next.Basis = _spec.Basis;
            }

            _design = target;
            _spec = next;
            _isPristineDefault = false;
            _explicitParams.Clear();
            if (keep)
            {
                _explicitParams.Add("L");
                _explicitParams.Add("W");
                if (target.SupportsHeight) _explicitParams.Add("H");
            }
            _lastIgnoredParams.Clear();
            _lastIgnoredParamDetails.Clear();
            _lastAdaptedParams.Clear();
            _activePartIndex = -1;
            _zoom = 1.0;
            _pan = new Vector(0, 0);
            _isDirty = false;
            _missingFields.Clear();
            _prefilledFields.Clear();
            _prefillSummary = "";

            if (keep)
                AdaptDependentParameters(false);

            if (recordRecent && _userLibrary != null)
            {
                try { _userLibrary.RecordRecentBox(target.Code); }
                catch { }
            }

            RebuildGeometry(true);
            if (_view != null)
            {
                RunOnUi(delegate { _view.ReloadFromSession(true); });
            }
        }

        public void LoadSpec(DielineSpec spec, bool recordRecent = true, bool resetView = true)
        {
            if (spec == null)
                throw new ArgumentNullException("spec");

            DielineSpec copy = spec.Clone();
            DielineDesign target = DielineCatalog.Get(copy.Id);
            copy.Style = target.Family;

            _design = target;
            _spec = copy;
            _isPristineDefault = false;
            _explicitParams.Clear();
            _lastIgnoredParams.Clear();
            _lastIgnoredParamDetails.Clear();
            _lastAdaptedParams.Clear();
            _activePartIndex = -1;
            if (resetView)
            {
                _zoom = 1.0;
                _pan = new Vector(0, 0);
            }
            _isDirty = false;

            if (recordRecent && _userLibrary != null)
            {
                try { _userLibrary.RecordRecentBox(target.Code); }
                catch { }
            }

            RebuildGeometry(true);
            if (_view != null)
            {
                RunOnUi(delegate { _view.ReloadFromSession(resetView); });
            }
        }

        public void ResetToSample()
        {
            if (_design == null)
                _design = DielineCatalog.Get(1);
            LoadSpec(_design.CreateSample(), false, true);
        }

        public void LoadSpecFromJsonFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到刀线参数文件。", filePath);
            FileInfo info = new FileInfo(filePath);
            if (info.Length > 100000)
                throw new ArgumentException("参数文件过大（超过 100 KB）");

            string json = File.ReadAllText(filePath, Encoding.UTF8);
            DielineSpec loaded = DielineExporter.DeserializeSpecJson(json);
            _isLibraryOpen = false;
            LoadSpec(loaded, true, true);
            if (_view != null)
            {
                RunOnUi(delegate { _view.CloseLibrary(); });
            }
        }

        public void SaveSpecToJsonFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("保存路径不能为空");
            if (!IsValid)
                throw new InvalidOperationException("当前参数未通过几何校验，无法保存。");
            File.WriteAllText(filePath, DielineExporter.SerializeSpecJson(_spec), Encoding.UTF8);
            _isDirty = false;
        }

        public void ApplyTemplate(DielineTemplate template)
        {
            if (template == null)
                throw new ArgumentNullException("template");
            DielineSpec spec = template.ToSpec();
            _isLibraryOpen = false;
            LoadSpec(spec, true, true);
            if (_view != null)
            {
                RunOnUi(delegate { _view.CloseLibrary(); });
            }
        }

        public DielineTemplate SaveCurrentAsTemplate(string templateName)
        {
            if (!IsValid)
                throw new InvalidOperationException("请先修正结构参数后再保存模板。");
            DielineTemplate tpl = _userLibrary.SaveTemplate(templateName, _spec, null);
            return tpl;
        }

        public bool RebuildGeometry(bool notifyEvents)
        {
            if (_spec == null)
                _spec = DielineCatalog.Get(1).CreateSample();
            if (_design == null || _design.Id != _spec.Id)
                _design = DielineCatalog.Get(_spec.Id);
            _spec.Style = _design.Family;

            DielineNet built;
            string error;
            if (DielineNet.TryBuild(_spec, out built, out error))
            {
                _net = built;
                _lastError = "";
                _checkReport = DielineCheck.Inspect(_spec, built);
                if (_activePartIndex >= built.Parts.Count)
                    _activePartIndex = -1;
                StatusText = _checkReport.HasWarnings
                    ? ("就绪 · " + _checkReport.WarningCount + " 项工艺提醒")
                    : "就绪";
                RunState = TaskRunState.Idle;
            }
            else
            {
                _net = null;
                _lastError = string.IsNullOrWhiteSpace(error) ? "参数校验失败，请检查尺寸" : error;
                _checkReport = DielineCheck.Inspect(_spec, null);
                StatusText = _lastError;
                RunState = TaskRunState.Error;
            }

            UpdateTitleAndSubtitle();

            if (notifyEvents)
            {
                RaiseModelChanged();
                RaiseStateChanged();
            }
            return _net != null;
        }

        public void OpenLibrary(string searchQuery = null, string category = null, string scope = null)
        {
            _isLibraryOpen = true;
            if (searchQuery != null)
                _librarySearchQuery = searchQuery;
            if (category != null)
                _libraryCategory = category;
            if (!string.IsNullOrWhiteSpace(scope))
                _libraryScope = scope;

            if (_view != null)
            {
                RunOnUi(delegate
                {
                    _view.OpenLibraryWithFilter(_librarySearchQuery, _libraryCategory, _libraryScope);
                });
            }

            Action cb = LibraryRequested;
            if (cb != null)
            {
                try { cb(); }
                catch { }
            }
        }

        public void CloseLibrary()
        {
            _isLibraryOpen = false;
            if (_view != null)
            {
                RunOnUi(delegate { _view.CloseLibrary(); });
            }
        }

        public DielineExportOptions BuildExportOptions(string formatOverride = null)
        {
            DielineExportOptions opt = new DielineExportOptions();
            string fmt = (formatOverride ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(fmt))
            {
                opt.ExportSvg = _exportSvg;
                opt.ExportDxf = _exportDxf;
                opt.ExportPdf = _exportPdf;
                opt.ExportCheckSvg = _exportCheckSvg;
                opt.ExportWorkOrder = _exportWorkOrder;
                opt.ExportSpecJson = true;
            }
            else if (fmt == "dxf")
            {
                opt.ExportSvg = false;
                opt.ExportDxf = true;
                opt.ExportPdf = false;
                opt.ExportCheckSvg = _exportCheckSvg;
                opt.ExportWorkOrder = _exportWorkOrder;
                opt.ExportSpecJson = true;
            }
            else if (fmt == "svg")
            {
                opt.ExportSvg = true;
                opt.ExportDxf = false;
                opt.ExportPdf = false;
                opt.ExportCheckSvg = _exportCheckSvg;
                opt.ExportWorkOrder = _exportWorkOrder;
                opt.ExportSpecJson = true;
            }
            else if (fmt == "pdf")
            {
                opt.ExportSvg = false;
                opt.ExportDxf = false;
                opt.ExportPdf = true;
                opt.ExportCheckSvg = _exportCheckSvg;
                opt.ExportWorkOrder = _exportWorkOrder;
                opt.ExportSpecJson = true;
            }
            else if (fmt == "workorder" || fmt == "txt" || fmt == "工单")
            {
                opt.ExportSvg = false;
                opt.ExportDxf = false;
                opt.ExportPdf = false;
                opt.ExportCheckSvg = false;
                opt.ExportWorkOrder = true;
                opt.ExportSpecJson = true;
            }
            else if (fmt == "checksvg" || fmt == "核尺寸")
            {
                opt.ExportSvg = false;
                opt.ExportDxf = false;
                opt.ExportPdf = false;
                opt.ExportCheckSvg = true;
                opt.ExportWorkOrder = false;
                opt.ExportSpecJson = false;
            }
            else
            {
                opt.ExportSvg = true;
                opt.ExportDxf = true;
                opt.ExportPdf = true;
                opt.ExportCheckSvg = true;
                opt.ExportWorkOrder = true;
                opt.ExportSpecJson = true;
            }

            if (Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy))
                opt.ConflictPolicy = Settings.ConflictPolicy;

            return opt;
        }

        public DielineExportResult ExportNow(string formatOverride = null, string outputRootOverride = null)
        {
            if (!IsValid)
                throw new InvalidOperationException(string.IsNullOrEmpty(_lastError) ? "请先修正刀线参数后再导出。" : _lastError);

            string targetBase = !string.IsNullOrWhiteSpace(outputRootOverride) ? outputRootOverride.Trim() : OutputRoot;
            if (string.IsNullOrWhiteSpace(targetBase))
            {
                targetBase = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "提效工具箱输出");
            }
            string dielineRoot = Path.Combine(targetBase, "包装刀线");

            RunState = TaskRunState.Running;
            StatusText = "正在导出刀线文件…";
            try
            {
                DielineExportOptions opt = BuildExportOptions(formatOverride);
                DielineExportResult res = DielineExporter.ExportDetailed(dielineRoot, _spec, opt);
                LastOutputDir = res.OutputDirectory;
                _lastExportSummary = res.Summary;
                _isDirty = false;
                RunState = TaskRunState.Completed;
                StatusText = "已导出 " + res.WrittenFiles.Count + " 个文件";

                RecordRecentExportTask(res);
                RaiseStateChanged();
                return res;
            }
            catch (Exception ex)
            {
                RunState = TaskRunState.Error;
                StatusText = "导出失败：" + ex.Message;
                RaiseStateChanged();
                throw;
            }
        }

        public AiConfirmationSpec BuildExportConfirmation(Dictionary<string, object> args)
        {
            string fmt = GetArgString(args, "format", "exportFormat") ?? "all";
            string outOverride = GetArgString(args, "outputRoot", "outputDir");
            string targetBase = !string.IsNullOrWhiteSpace(outOverride) ? outOverride.Trim() : OutputRoot;
            string dest = Path.Combine(targetBase, "包装刀线");

            string fmtLabel = FormatExportDisplayLabel(fmt);
            string boxTitle = _design != null ? _design.Title : ("HX" + (_spec != null ? _spec.Id : 1));
            string dimText = _spec != null
                ? (_design != null && !_design.SupportsHeight
                    ? (DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm")
                    : (_spec.SizeText + " mm"))
                : "--";

            AiConfirmationSpec spec = new AiConfirmationSpec();
            spec.Title = "确认导出包装刀线";
            spec.Summary = "将导出 " + boxTitle + "（" + dimText + "）为 " + fmtLabel;
            spec.ConfirmLabel = "导出刀线";
            spec.CancelLabel = "取消";
            spec.Details = new Dictionary<string, string>();
            spec.Details["盒型"] = boxTitle;
            spec.Details["尺寸"] = dimText + "（" + DielineSpec.GetBasisDisplayName(_spec != null ? _spec.Basis : 0) + "）";
            spec.Details["纸厚"] = (_spec != null ? DielineNet.FormatMm(_spec.Board) : "0.5") + " mm";
            spec.Details["格式"] = fmtLabel;
            spec.Details["输出目录"] = dest;
            spec.Details["打样说明"] = DielineCatalog.SamplingDisclaimer;
            return spec;
        }

        public override Dictionary<string, object> CaptureAsDefaults()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            double board = _spec != null ? _spec.Board : 0.5;
            int presetIdx = PaperPreset.FindIndexByThickness(board);
            d["material"] = presetIdx > 0 && presetIdx < PaperPreset.All.Length ? PaperPreset.All[presetIdx].Name : "自定义";
            d["board"] = Math.Round(board, 3);
            d["basis"] = _spec != null ? _spec.Basis : 0;
            d["enableRelief"] = _spec != null ? _spec.EnableRelief : true;
            d["reliefGap"] = _spec != null ? Math.Round(_spec.ReliefGap, 2) : 0.0;
            d["slotWidth"] = _spec != null ? Math.Round(_spec.SlotWidth, 2) : 0.0;
            d["enableReverseCrease"] = _spec != null ? _spec.EnableReverseCrease : false;
            d["exportSvg"] = _exportSvg;
            d["exportDxf"] = _exportDxf;
            d["exportPdf"] = _exportPdf;
            d["exportWorkOrder"] = _exportWorkOrder;
            d["exportCheckSvg"] = _exportCheckSvg;
            d["showDimensions"] = _showDimensions;
            d["keepDimensionsOnSwitch"] = _keepDimensionsOnSwitch;
            return d;
        }

        public override void ApplyDefaults(Dictionary<string, object> defaults)
        {
            if (defaults == null)
                return;
            base.ApplyDefaults(defaults);
            ApplyDefaultsInternal(defaults, true);
        }

        public SettingsValidationResult SaveCurrentAsPluginDefaults()
        {
            Dictionary<string, object> snapshot = CaptureAsDefaults();
            SettingsValidationResult validation;

            if (HostV2 != null)
            {
                validation = HostV2.SavePluginDefaults("dieline", snapshot);
            }
            else if (Settings != null)
            {
                Settings.TryUpdatePluginDefaults("dieline", snapshot, null, out validation, true);
            }
            else
            {
                validation = SettingsValidationResult.Valid();
            }

            if (validation != null && validation.IsValid)
            {
                NotifyToast("已设为新建刀线任务默认值（不影响其他已打开标签）", ToastLevel.Success);
            }
            else
            {
                string err = validation != null && !string.IsNullOrEmpty(validation.FirstError)
                    ? validation.FirstError
                    : "默认值校验失败，原默认配置未修改。";
                NotifyToast(err, ToastLevel.Error);
            }
            return validation ?? SettingsValidationResult.Valid();
        }

        public override ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            if (payload == null)
                return ToolPrefillResult.Ok("");

            _missingFields.Clear();
            _prefilledFields.Clear();
            _prefillSummary = "";

            if (payload.AttachedFiles != null && payload.AttachedFiles.Length > 0)
            {
                for (int i = 0; i < payload.AttachedFiles.Length; i++)
                {
                    string fp = payload.AttachedFiles[i];
                    if (!string.IsNullOrWhiteSpace(fp) && File.Exists(fp)
                        && string.Equals(Path.GetExtension(fp), ".json", StringComparison.OrdinalIgnoreCase))
                    {
                        try { LoadSpecFromJsonFile(fp); }
                        catch { }
                        break;
                    }
                }
            }

            if (payload.Parameters != null && payload.Parameters.Count > 0)
            {
                ApplyParametersDictionary(payload.Parameters, false);
            }

            if (payload.PrefilledFields != null)
            {
                for (int i = 0; i < payload.PrefilledFields.Count; i++)
                {
                    string f = payload.PrefilledFields[i];
                    if (!string.IsNullOrWhiteSpace(f) && !_prefilledFields.Contains(f))
                        _prefilledFields.Add(f);
                }
            }

            if (payload.MissingFields != null)
            {
                for (int i = 0; i < payload.MissingFields.Count; i++)
                {
                    string f = payload.MissingFields[i];
                    if (!string.IsNullOrWhiteSpace(f) && !_missingFields.Contains(f))
                        _missingFields.Add(f);
                }
            }

            if (_prefilledFields.Count > 0)
                _prefillSummary = "AI 已预填参数";

            if (_view != null)
            {
                RunOnUi(delegate { _view.ReloadFromSession(true); });
            }

            if (_missingFields.Count > 0)
            {
                return ToolPrefillResult.NeedsInput(
                    _missingFields[0],
                    _missingFields,
                    "已预填当前刀线结构，请确认或补齐标红尺寸参数。");
            }

            return ToolPrefillResult.Ok(_design != null ? ("已载入 " + _design.Title) : "已载入刀线参数");
        }

        public override AiToolResult ExecuteAiCommand(
            string toolName,
            Dictionary<string, object> args,
            Action<string> progress,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(toolName))
                return AiToolResult.Fail("未指定刀线命令。");

            string cmd = toolName.Trim().ToLowerInvariant();
            if (cmd == "dieline_generate" || cmd == "dieline_preview")
            {
                return RunOnUiResult(delegate { return ExecuteAiGenerateOrUpdate(args, false); });
            }
            if (cmd == "dieline_update")
            {
                return RunOnUiResult(delegate { return ExecuteAiGenerateOrUpdate(args, true); });
            }
            if (cmd == "dieline_search_boxes")
            {
                return RunOnUiResult(delegate { return ExecuteAiSearchBoxes(args); });
            }
            if (cmd == "dieline_recommend" || cmd == "dieline_recommend_boxes")
            {
                return RunOnUiResult(delegate { return ExecuteAiRecommendBoxes(args); });
            }
            if (cmd == "dieline_inspect" || cmd == "dieline_inspect_state")
            {
                return RunOnUiResult(delegate { return ExecuteAiInspect(args); });
            }
            if (cmd == "dieline_autofix" || cmd == "dieline_auto_fix")
            {
                return RunOnUiResult(delegate { return ExecuteAiAutoFix(args); });
            }
            if (cmd == "dieline_export")
            {
                return RunOnUiResult(delegate { return ExecuteAiExport(args); });
            }

            return null;
        }

        private AiToolResult ExecuteAiGenerateOrUpdate(Dictionary<string, object> args, bool isUpdate)
        {
            _missingFields.Clear();
            _prefilledFields.Clear();
            _prefillSummary = isUpdate ? "AI 已更新参数" : "AI 已生成刀线";

            string[] missingFromArgs = GetArgStringArray(args, "missingFields");
            for (int i = 0; i < missingFromArgs.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(missingFromArgs[i]) && !_missingFields.Contains(missingFromArgs[i]))
                    _missingFields.Add(missingFromArgs[i]);
            }

            bool switchedBox = ApplyParametersDictionary(args, isUpdate);

            int partIdx;
            if (TryGetArgInt(args, out partIdx, "partIndex"))
            {
                ActivePartIndex = partIdx;
            }
            else
            {
                string partName = GetArgString(args, "part");
                if (!string.IsNullOrWhiteSpace(partName) && _net != null)
                {
                    if (string.Equals(partName.Trim(), "all", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(partName.Trim(), "全部", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivePartIndex = -1;
                    }
                    else
                    {
                        for (int i = 0; i < _net.Parts.Count; i++)
                        {
                            if (_net.Parts[i].Name.IndexOf(partName.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                ActivePartIndex = i;
                                break;
                            }
                        }
                    }
                }
            }

            bool showDims;
            if (TryGetArgBool(args, out showDims, "showDimensions"))
                _showDimensions = showDims;

            bool showPartLabels;
            if (TryGetArgBool(args, out showPartLabels, "showPartLabels", "partLabels"))
                _showPartLabels = showPartLabels;

            double reqZoom;
            if (TryGetArgDouble(args, out reqZoom, "zoom") && reqZoom >= 0.25 && reqZoom <= 24.0)
                _zoom = reqZoom;

            _isLibraryOpen = false;
            if (_view != null)
            {
                _view.CloseLibrary();
                _view.ReloadFromSession(switchedBox || !isUpdate);
            }
            if (_prefilledFields.Count > 0)
            {
                HighlightParamsTemporarily(_prefilledFields, 3500);
            }

            Dictionary<string, object> data = BuildResultData();
            if (!IsValid)
            {
                AiToolResult fail = AiToolResult.Fail("刀线参数未通过校验：" + _lastError);
                fail.NavigateKey = "dieline";
                fail.TargetTaskId = TaskId;
                fail.Data = data;
                return fail;
            }

            string dimText = _design.SupportsHeight
                ? (_spec.SizeText + " mm")
                : (DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm");
            string actionVerb = isUpdate ? "已更新" : "已生成";
            StringBuilder msgSb = new StringBuilder();
            msgSb.Append(actionVerb).Append(" ").Append(_design.Title).Append("（").Append(dimText)
                .Append("，").Append(DielineSpec.GetBasisDisplayName(_spec.Basis))
                .Append("，纸厚 ").Append(DielineNet.FormatMm(_spec.Board)).Append(" mm，展开 ")
                .Append(DielineNet.FormatMm(_net.Width)).Append(" × ").Append(DielineNet.FormatMm(_net.Height)).Append(" mm）。");

            if (_lastAdaptedParams.Count > 0)
            {
                msgSb.Append(" 已自动联动调整：").Append(string.Join("；", _lastAdaptedParams.ToArray())).Append("。");
            }
            if (_lastIgnoredParamDetails.Count > 0)
            {
                msgSb.Append(" 注意：").Append(string.Join("；", _lastIgnoredParamDetails.ToArray())).Append("。");
            }
            if (_checkReport != null && _checkReport.HasWarnings)
            {
                List<DielineIssue> warns = _checkReport.Issues.Where(i => i.Severity == DielineIssueSeverity.Warning).ToList();
                msgSb.Append(" 工艺提醒（").Append(warns.Count).Append(" 项）：");
                for (int i = 0; i < Math.Min(2, warns.Count); i++)
                {
                    if (i > 0) msgSb.Append("；");
                    msgSb.Append(warns[i].Message);
                }
            }
            if (_missingFields.Count > 0)
            {
                msgSb.Append(" 当前暂按标准尺寸预览，如需调整可补充：").Append(string.Join("、", _missingFields.ToArray())).Append("。");
            }

            AiToolResult ok = AiToolResult.Ok(msgSb.ToString(), data);
            ok.NavigateKey = "dieline";
            ok.NavigateLabel = "查看包装刀线";
            ok.TargetTaskId = TaskId;
            if (_missingFields.Count > 0)
                ok.MissingFields = new List<string>(_missingFields);
            return ok;
        }

        private AiToolResult ExecuteAiSearchBoxes(Dictionary<string, object> args)
        {
            string query = (GetArgString(args, "query", "keyword", "box") ?? "").Trim();
            string category = (GetArgString(args, "category", "group") ?? "").Trim();
            bool openLib = true;
            bool parsedOpen;
            if (TryGetArgBool(args, out parsedOpen, "openLibrary"))
                openLib = parsedOpen;

            int limit = 30;
            int parsedLimit;
            if (TryGetArgInt(args, out parsedLimit, "limit") && parsedLimit > 0)
                limit = Math.Min(140, parsedLimit);

            List<DielineDesign> matches = DielineCatalog.Search(query, string.IsNullOrEmpty(category) ? null : category);
            bool usedSemanticFallback = false;
            if (matches.Count == 0 && !string.IsNullOrEmpty(query) && string.IsNullOrEmpty(category))
            {
                List<DielineRecommendation> recs = DielineCatalog.RecommendFromText(query, null, null, null, Math.Min(10, limit));
                for (int i = 0; i < recs.Count; i++)
                {
                    if (recs[i].Design != null) matches.Add(recs[i].Design);
                }
                usedSemanticFallback = matches.Count > 0;
            }
            if (openLib)
            {
                OpenLibrary(query, category, "all");
            }

            List<object> items = new List<object>();
            StringBuilder sb = new StringBuilder();
            int showCount = Math.Min(matches.Count, limit);
            sb.Append(usedSemanticFallback ? "按场景语义推荐了 " : "共找到 ").Append(matches.Count).Append(" 款匹配盒型");
            if (!string.IsNullOrEmpty(query))
                sb.Append("（关键词：「" + query + "」）");
            sb.Append(openLib ? "，已在包装刀线盒型库中筛选展示：" : "：");

            for (int i = 0; i < showCount; i++)
            {
                DielineDesign d = matches[i];
                DielineBoxProfile prof = d.Profile;
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["id"] = d.Id;
                row["code"] = d.Code;
                row["name"] = d.Name;
                row["group"] = d.Group;
                row["family"] = d.Family.ToString();
                row["hintText"] = d.HintText;
                row["supportsWindow"] = d.SupportsWindow;
                row["isLockBottom"] = d.IsLockBottomBox;
                row["isFactoryMailer"] = d.IsFactoryMailer;
                if (prof != null)
                {
                    row["materialClass"] = prof.MaterialClass;
                    row["recommendedMaterial"] = prof.RecommendedMaterialName;
                    row["defaultBoardMm"] = prof.DefaultBoardMm;
                    row["loadRating"] = prof.LoadRating;
                    row["pros"] = prof.Pros;
                    row["cons"] = prof.Cons;
                }
                items.Add(row);

                if (i < 12)
                {
                    sb.Append(i == 0 ? " " : "、");
                    sb.Append(d.Code + " " + d.Name);
                }
            }
            if (matches.Count > 12)
                sb.Append(" 等 " + matches.Count + " 款");

            Dictionary<string, object> data = new Dictionary<string, object>();
            data["query"] = query;
            data["category"] = category;
            data["count"] = matches.Count;
            data["semanticFallback"] = usedSemanticFallback;
            data["matches"] = items;

            AiToolResult res = AiToolResult.Ok(sb.ToString(), data);
            res.NavigateKey = "dieline";
            res.NavigateLabel = "打开盒型库";
            res.TargetTaskId = TaskId;
            return res;
        }

        private AiToolResult ExecuteAiRecommendBoxes(Dictionary<string, object> args)
        {
            DielineRecommendationQuery q = new DielineRecommendationQuery();
            q.Query = GetArgString(args, "query", "keyword", "requirements", "text") ?? "";
            q.ProductName = GetArgString(args, "productName", "product") ?? "";
            q.Scenario = GetArgString(args, "scenario", "usage", "channel") ?? "";
            q.LoadLevel = GetArgString(args, "loadLevel", "weight", "load") ?? "";

            double dv;
            if (TryGetArgDouble(args, out dv, "length", "l", "productLength") && dv > 0) q.LengthMm = dv;
            if (TryGetArgDouble(args, out dv, "width", "w", "productWidth") && dv > 0) q.WidthMm = dv;
            if (TryGetArgDouble(args, out dv, "height", "h", "productHeight") && dv > 0) q.HeightMm = dv;

            bool bv;
            if (TryGetArgBool(args, out bv, "requireWindow", "window")) q.RequireWindow = bv;
            if (TryGetArgBool(args, out bv, "requireHandle", "handle")) q.RequireHandle = bv;
            if (TryGetArgBool(args, out bv, "requireHanger", "hanger")) q.RequireHanger = bv;
            if (TryGetArgBool(args, out bv, "requireGlueFree", "glueFree")) q.RequireGlueFree = bv;
            if (TryGetArgBool(args, out bv, "requireDoubleWall", "doubleWall")) q.RequireDoubleWall = bv;
            if (TryGetArgBool(args, out bv, "requireTearStrip", "tearStrip")) q.RequireTearStrip = bv;
            if (TryGetArgBool(args, out bv, "preferRigidGift", "rigidGift")) q.PreferRigidGift = bv;

            string[] exArr = GetArgStringArray(args, "excludedKeywords", "exclude", "avoid");
            for (int i = 0; i < exArr.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(exArr[i]))
                    q.ExcludedKeywords.Add(exArr[i]);
            }

            int limit;
            if (TryGetArgInt(args, out limit, "limit") && limit > 0)
                q.Limit = Math.Min(15, limit);

            List<DielineRecommendation> recs = DielineCatalog.Recommend(q);
            List<object> recList = new List<object>();
            StringBuilder sb = new StringBuilder();
            sb.Append("根据需求推荐以下 ").Append(recs.Count).Append(" 款包装盒型：");
            for (int i = 0; i < recs.Count; i++)
            {
                DielineRecommendation r = recs[i];
                recList.Add(r.ToDictionary());
                sb.AppendLine();
                sb.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(". ")
                  .Append(r.Design.Code).Append(" ").Append(r.Design.Name)
                  .Append("（评分 ").Append(r.Score).Append("，建议纸材：").Append(r.RecommendedMaterial).Append("）");
                if (r.MatchedReasons.Count > 0)
                    sb.Append(" — ").Append(string.Join("；", r.MatchedReasons.Take(2).ToArray()));
            }

            bool openLib = false;
            if (TryGetArgBool(args, out openLib, "openLibrary") && openLib)
                OpenLibrary(q.Query, "", "all");

            Dictionary<string, object> data = new Dictionary<string, object>();
            data["query"] = q.Query;
            data["count"] = recs.Count;
            data["recommendations"] = recList;
            if (recs.Count > 0 && recs[0].Design != null)
            {
                data["topBoxCode"] = recs[0].Design.Code;
                data["topBoxId"] = recs[0].Design.Id;
                data["topBoxName"] = recs[0].Design.Name;
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), data);
            res.NavigateKey = "dieline";
            res.NavigateLabel = "查看包装刀线";
            res.TargetTaskId = TaskId;
            return res;
        }

        private AiToolResult ExecuteAiInspect(Dictionary<string, object> args)
        {
            if (_checkReport == null && _spec != null)
                _checkReport = DielineCheck.Inspect(_spec, _net);

            Dictionary<string, object> data = BuildResultData();
            StringBuilder sb = new StringBuilder();
            sb.Append(BuildLiveUiSummary());
            if (_spec != null)
            {
                double inL, inW, inH, cL, cW, cH, outL, outW, outH;
                _spec.ComputeDimensionEnvelope(out inL, out inW, out inH, out cL, out cW, out cH, out outL, out outW, out outH);
                sb.Append("；有效内空约 ").Append(DielineNet.FormatMm(inL)).Append("×").Append(DielineNet.FormatMm(inW));
                if (_design == null || _design.SupportsHeight) sb.Append("×").Append(DielineNet.FormatMm(inH));
                sb.Append(" mm，外径约 ").Append(DielineNet.FormatMm(outL)).Append("×").Append(DielineNet.FormatMm(outW));
                if (_design == null || _design.SupportsHeight) sb.Append("×").Append(DielineNet.FormatMm(outH));
                sb.Append(" mm");
            }
            if (_checkReport != null && _checkReport.HasWarnings)
            {
                List<DielineIssue> warns = _checkReport.Issues.Where(i => i.Severity == DielineIssueSeverity.Warning).ToList();
                sb.AppendLine();
                sb.Append("工艺检查发现 ").Append(warns.Count).Append(" 项提醒：");
                for (int i = 0; i < warns.Count; i++)
                {
                    sb.AppendLine();
                    sb.Append("• [").Append(warns[i].Code).Append("] ").Append(warns[i].Message);
                    if (!string.IsNullOrEmpty(warns[i].ParamName) && !string.IsNullOrEmpty(warns[i].SuggestedDisplay))
                        sb.Append("（建议 ").Append(warns[i].ParamName).Append(" -> ").Append(warns[i].SuggestedDisplay).Append("）");
                }
            }
            else if (IsValid)
            {
                sb.Append("；几何与工艺检查全部通过。");
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), data);
            res.NavigateKey = "dieline";
            res.NavigateLabel = "查看包装刀线";
            res.TargetTaskId = TaskId;
            return res;
        }

        private AiToolResult ExecuteAiAutoFix(Dictionary<string, object> args)
        {
            bool includeMaterial = false;
            bool includeOrientation = false;
            TryGetArgBool(args, out includeMaterial, "includeMaterial", "fixMaterial");
            TryGetArgBool(args, out includeOrientation, "includeOrientation", "fixOrientation");

            if (_checkReport == null && _spec != null)
                _checkReport = DielineCheck.Inspect(_spec, _net);

            int warningsBefore = _checkReport != null ? _checkReport.WarningCount : 0;
            Dictionary<string, object> patch = _checkReport != null
                ? _checkReport.BuildAutoFixArgs(includeMaterial, includeOrientation)
                : new Dictionary<string, object>();

            if (patch.Count == 0)
            {
                Dictionary<string, object> noFixData = BuildResultData();
                noFixData["fixedCount"] = 0;
                noFixData["warningsBefore"] = warningsBefore;
                noFixData["warningsAfter"] = warningsBefore;
                noFixData["appliedFixes"] = new Dictionary<string, object>();
                string noFixMsg = warningsBefore == 0
                    ? "当前刀线无工艺警告，无需修复。"
                    : ("当前有 " + warningsBefore + " 项提醒需要人工确认（如纸材/盒型方向选择），未自动改动。");
                AiToolResult okNoFix = AiToolResult.Ok(noFixMsg, noFixData);
                okNoFix.NavigateKey = "dieline";
                okNoFix.TargetTaskId = TaskId;
                return okNoFix;
            }

            ApplyParametersDictionary(patch, true);
            if (_view != null)
            {
                _view.ReloadFromSession(false);
            }

            int warningsAfter = _checkReport != null ? _checkReport.WarningCount : 0;
            Dictionary<string, object> data = BuildResultData();
            data["fixedCount"] = patch.Count;
            data["warningsBefore"] = warningsBefore;
            data["warningsAfter"] = warningsAfter;
            data["appliedFixes"] = new Dictionary<string, object>(patch);

            List<string> fixSummary = new List<string>();
            foreach (KeyValuePair<string, object> kv in patch)
                fixSummary.Add(kv.Key + "=" + Convert.ToString(kv.Value, CultureInfo.InvariantCulture));

            string msg = "已自动修复 " + patch.Count + " 项工艺参数（" + string.Join("，", fixSummary.ToArray())
                + "），工艺警告从 " + warningsBefore + " 项降至 " + warningsAfter + " 项。";

            AiToolResult res = IsValid ? AiToolResult.Ok(msg, data) : AiToolResult.Fail("自动修复后未通过几何校验：" + _lastError);
            res.Data = data;
            res.NavigateKey = "dieline";
            res.NavigateLabel = "查看包装刀线";
            res.TargetTaskId = TaskId;
            return res;
        }

        private AiToolResult ExecuteAiExport(Dictionary<string, object> args)
        {
            string format = GetArgString(args, "format", "exportFormat") ?? "all";
            string outRoot = GetArgString(args, "outputRoot", "outputDir");
            try
            {
                DielineExportResult exp = ExportNow(format, outRoot);
                if (_view != null)
                {
                    _view.SyncExportStateAfterRun(exp);
                }

                Dictionary<string, object> data = BuildResultData();
                data["format"] = format;
                data["outputDirectory"] = exp.OutputDirectory;
                data["files"] = new List<string>(exp.WrittenFiles);

                AiToolResult res = AiToolResult.Ok(
                    exp.Summary + "（" + DielineCatalog.SamplingDisclaimer + "）",
                    data);
                res.OutputFolder = exp.OutputDirectory;
                res.NavigateKey = "dieline";
                res.NavigateLabel = "查看包装刀线";
                res.TargetTaskId = TaskId;
                return res;
            }
            catch (Exception ex)
            {
                AiToolResult fail = AiToolResult.Fail("刀线导出失败：" + ex.Message);
                fail.NavigateKey = "dieline";
                fail.TargetTaskId = TaskId;
                return fail;
            }
        }

        private bool ApplyParametersDictionary(Dictionary<string, object> args, bool preserveExisting)
        {
            if (args == null)
                return false;

            _lastIgnoredParams.Clear();
            _lastIgnoredParamDetails.Clear();
            _lastAdaptedParams.Clear();
            _isPristineDefault = false;

            bool switchedBox = false;
            DielineDesign resolvedDesign = null;

            int explicitId;
            if (TryGetArgInt(args, out explicitId, "boxId", "id"))
            {
                resolvedDesign = DielineCatalog.TryGet(explicitId);
            }
            if (resolvedDesign == null)
            {
                string boxQuery = GetArgString(args, "box", "boxCode", "boxName", "boxType");
                if (!string.IsNullOrWhiteSpace(boxQuery))
                {
                    resolvedDesign = DielineCatalog.ResolveBestMatch(boxQuery);
                }
            }

            bool keepDims = preserveExisting || _keepDimensionsOnSwitch;
            bool parsedKeep;
            if (TryGetArgBool(args, out parsedKeep, "keepDimensions"))
                keepDims = parsedKeep;

            if (resolvedDesign != null && (!preserveExisting || _design == null || resolvedDesign.Id != _design.Id))
            {
                DielineSpec next = resolvedDesign.CreateSample();
                if (keepDims && _spec != null)
                {
                    next.L = _spec.L;
                    next.W = _spec.W;
                    if (resolvedDesign.SupportsHeight && (_design == null || _design.SupportsHeight))
                        next.H = _spec.H;
                    next.Basis = _spec.Basis;
                }
                _design = resolvedDesign;
                _spec = next;
                _explicitParams.Clear();
                if (keepDims)
                {
                    _explicitParams.Add("L");
                    _explicitParams.Add("W");
                    if (resolvedDesign.SupportsHeight) _explicitParams.Add("H");
                }
                _activePartIndex = -1;
                switchedBox = true;
                MarkPrefilled("box");
                if (_userLibrary != null)
                {
                    try { _userLibrary.RecordRecentBox(resolvedDesign.Code); }
                    catch { }
                }
            }

            if (_design == null)
                _design = DielineCatalog.Get(_spec != null ? _spec.Id : 1);

            double dv;
            int iv;
            bool bv;
            bool dimsChanged = switchedBox;
            bool boardChanged = switchedBox;
            bool explicitWindowSizeSet = false;

            // 1. Product-driven inner sizing (productLength/Width/Height + clearanceMm -> Basis = 1 Inner)
            double prodL, prodW, prodH;
            bool hasProdL = TryGetArgDouble(args, out prodL, "productLength", "prodL") && prodL > 0;
            bool hasProdW = TryGetArgDouble(args, out prodW, "productWidth", "prodW") && prodW > 0;
            bool hasProdH = TryGetArgDouble(args, out prodH, "productHeight", "prodH") && prodH > 0;
            if (hasProdL || hasProdW || hasProdH)
            {
                double clearance = 2.0;
                double parsedClr;
                if (TryGetArgDouble(args, out parsedClr, "clearanceMm", "clearance") && parsedClr >= 0)
                    clearance = parsedClr;

                double pL = hasProdL ? prodL : _spec.L;
                double pW = hasProdW ? prodW : _spec.W;
                double pH = hasProdH ? prodH : _spec.H;
                double boxInL, boxInW, boxInH;
                DielineSpec.ComputeProductBoxDimensions(pL, pW, pH, clearance, out boxInL, out boxInW, out boxInH);
                if (hasProdL) { _spec.L = boxInL; MarkPrefilled("L"); _explicitParams.Add("L"); }
                if (hasProdW) { _spec.W = boxInW; MarkPrefilled("W"); _explicitParams.Add("W"); }
                if (hasProdH && _design.SupportsHeight) { _spec.H = boxInH; MarkPrefilled("H"); _explicitParams.Add("H"); }
                _spec.Basis = 1;
                MarkPrefilled("Basis");
                _explicitParams.Add("Basis");
                dimsChanged = true;
                _lastAdaptedParams.Add("按产品尺寸 + 单边 " + DielineNet.FormatMm(clearance) + " mm 余量设为内尺寸");
            }

            // 2. Absolute L / W / H
            if (TryGetArgDouble(args, out dv, "length", "l") && dv > 0)
            {
                _spec.L = dv; MarkPrefilled("L"); _explicitParams.Add("L"); dimsChanged = true;
            }
            if (TryGetArgDouble(args, out dv, "width", "w") && dv > 0)
            {
                _spec.W = dv; MarkPrefilled("W"); _explicitParams.Add("W"); dimsChanged = true;
            }
            if (TryGetArgDouble(args, out dv, "height", "h") && dv > 0)
            {
                if (_design.SupportsHeight)
                {
                    _spec.H = dv; MarkPrefilled("H"); _explicitParams.Add("H"); dimsChanged = true;
                }
                else
                {
                    RecordIgnoredParam("height", "盒高 H");
                }
            }

            // 3. Relative L / W / H deltas & uniform scaling
            if (TryGetArgDouble(args, out dv, "deltaLength", "dL") && Math.Abs(dv) > 0.0001)
            {
                _spec.L = Math.Round(Math.Max(10.0, _spec.L + dv), 2);
                MarkPrefilled("L"); _explicitParams.Add("L"); dimsChanged = true;
            }
            if (TryGetArgDouble(args, out dv, "deltaWidth", "dW") && Math.Abs(dv) > 0.0001)
            {
                _spec.W = Math.Round(Math.Max(10.0, _spec.W + dv), 2);
                MarkPrefilled("W"); _explicitParams.Add("W"); dimsChanged = true;
            }
            if (TryGetArgDouble(args, out dv, "deltaHeight", "dH") && Math.Abs(dv) > 0.0001)
            {
                if (_design.SupportsHeight)
                {
                    _spec.H = Math.Round(Math.Max(10.0, _spec.H + dv), 2);
                    MarkPrefilled("H"); _explicitParams.Add("H"); dimsChanged = true;
                }
                else
                {
                    RecordIgnoredParam("deltaHeight", "盒高增量");
                }
            }

            double scaleMult = 0;
            if (TryGetArgDouble(args, out dv, "scaleFactor") && dv > 0)
            {
                scaleMult = Math.Max(0.2, Math.Min(5.0, dv));
            }
            else if (TryGetArgDouble(args, out dv, "scalePercent") && Math.Abs(dv) > 0.0001)
            {
                scaleMult = Math.Max(0.2, Math.Min(5.0, 1.0 + dv / 100.0));
            }
            if (scaleMult > 0 && Math.Abs(scaleMult - 1.0) > 0.0001)
            {
                _spec.L = Math.Round(Math.Max(10.0, _spec.L * scaleMult), 1);
                _spec.W = Math.Round(Math.Max(10.0, _spec.W * scaleMult), 1);
                MarkPrefilled("L"); _explicitParams.Add("L");
                MarkPrefilled("W"); _explicitParams.Add("W");
                if (_design.SupportsHeight)
                {
                    _spec.H = Math.Round(Math.Max(10.0, _spec.H * scaleMult), 1);
                    MarkPrefilled("H"); _explicitParams.Add("H");
                }
                dimsChanged = true;
                _lastAdaptedParams.Add("整体缩放 ×" + DielineNet.FormatMm(scaleMult));
            }

            // 4. Explicit tubular/lock-bottom face orientation switcher ("standing"/"small", "landscape"/"narrow", "flat"/"large")
            object orientObj = FindArg(args, "bottomOrientation", "orientation", "lockBottomOrientation", "锁底面朝向");
            if (orientObj != null)
            {
                if (_design.IsTubularCarton && _design.SupportsHeight)
                {
                    int orientMode = ParseTubularOrientationArg(orientObj, -1);
                    if (orientMode >= 0)
                    {
                        double nL, nW, nH;
                        DielineSpec.ComputeTubularOrientation(_spec.L, _spec.W, _spec.H, orientMode, out nL, out nW, out nH);
                        _spec.L = nL;
                        _spec.W = nW;
                        _spec.H = nH;
                        MarkPrefilled("L"); _explicitParams.Add("L");
                        MarkPrefilled("W"); _explicitParams.Add("W");
                        MarkPrefilled("H"); _explicitParams.Add("H");
                        MarkPrefilled("BottomMainPos");
                        dimsChanged = true;
                    }
                }
                else
                {
                    RecordIgnoredParam("bottomOrientation", "锁底/开口面朝向");
                }
            }

            // Guarantee L >= W on boxes that structurally require length >= width (e.g. lock-bottom, carton, bag)
            if (_design.RequiresLengthGeWidth && _spec.L < _spec.W)
            {
                double tmp = _spec.L;
                _spec.L = _spec.W;
                _spec.W = tmp;
                MarkPrefilled("L");
                MarkPrefilled("W");
                dimsChanged = true;
            }

            // 5. Material, absolute thickness, & relative thickness stepping
            string material = GetArgString(args, "material", "stock", "paper");
            if (!string.IsNullOrWhiteSpace(material))
            {
                PaperPreset preset;
                if (PaperPreset.TryResolve(material, out preset))
                {
                    _spec.Board = preset.ThicknessMm;
                    MarkPrefilled("Board"); _explicitParams.Add("Board"); boardChanged = true;
                }
            }
            if (TryGetArgDouble(args, out dv, "thickness", "board") && dv >= 0)
            {
                _spec.Board = dv;
                MarkPrefilled("Board"); _explicitParams.Add("Board"); boardChanged = true;
            }
            object boardStepObj = FindArg(args, "boardStep", "materialStep");
            if (boardStepObj != null)
            {
                int steps = ParseBoardStepArg(boardStepObj);
                if (steps != 0)
                {
                    double cur = _spec.Board;
                    PaperPreset stepped = null;
                    int count = Math.Min(6, Math.Abs(steps));
                    for (int si = 0; si < count; si++)
                    {
                        stepped = steps > 0 ? PaperPreset.StepThicker(cur) : PaperPreset.StepThinner(cur);
                        cur = stepped.ThicknessMm;
                    }
                    if (stepped != null)
                    {
                        _spec.Board = stepped.ThicknessMm;
                        MarkPrefilled("Board"); _explicitParams.Add("Board"); boardChanged = true;
                        _lastAdaptedParams.Add("纸厚调至 " + stepped.Name + "（" + DielineNet.FormatMm(stepped.ThicknessMm) + " mm）");
                    }
                }
            }
            if (TryGetArgDouble(args, out dv, "deltaThickness") && Math.Abs(dv) > 0.0001)
            {
                _spec.Board = Math.Round(Math.Max(0.1, Math.Min(10.0, _spec.Board + dv)), 2);
                MarkPrefilled("Board"); _explicitParams.Add("Board"); boardChanged = true;
            }

            object basisObj = FindArg(args, "basis", "dimensionBasis");
            if (basisObj != null)
            {
                int bVal = ParseBasisArg(basisObj, _spec.Basis);
                _spec.Basis = bVal;
                MarkPrefilled("Basis"); _explicitParams.Add("Basis"); dimsChanged = true;
            }

            // 6. Structural & craft parameters with strict box-applicability checks
            bool isMailer = _design.Family == DielineStyleId.Mailer || _design.Family == DielineStyleId.MailerLock || _design.Family == DielineStyleId.Return;
            bool hasExplicitSlotArg = false;
            bool hasExplicitGapArg = false;

            if (TryGetArgDouble(args, out dv, "glue"))
            {
                if (CheckApplicableOrIgnore("glue", "糊口/糊耳")) { _spec.Glue = dv; MarkPrefilled("Glue"); _explicitParams.Add("Glue"); }
            }
            if (TryGetArgDouble(args, out dv, "tuck"))
            {
                if (CheckApplicableOrIgnore("tuck", "插口/插舌")) { _spec.Tuck = dv; MarkPrefilled("Tuck"); _explicitParams.Add("Tuck"); }
            }
            if (TryGetArgDouble(args, out dv, "ear"))
            {
                if (CheckApplicableOrIgnore("ear", "耳朵/防尘翼")) { _spec.Ear = dv; MarkPrefilled("Ear"); _explicitParams.Add("Ear"); }
            }
            if (TryGetArgDouble(args, out dv, "radius"))
            {
                if (CheckApplicableOrIgnore("radius", "圆角半径")) { _spec.Radius = dv; MarkPrefilled("Radius"); _explicitParams.Add("Radius"); }
            }
            if (TryGetArgDouble(args, out dv, "finger"))
            {
                if (CheckApplicableOrIgnore("finger", "指扣直径")) { _spec.Finger = dv; MarkPrefilled("Finger"); _explicitParams.Add("Finger"); }
            }
            if (TryGetArgDouble(args, out dv, "gap"))
            {
                if (CheckApplicableOrIgnore("gap", isMailer ? "背脊/双折间距" : "配合间隙"))
                {
                    _spec.Gap = dv; MarkPrefilled("Gap"); _explicitParams.Add("Gap"); hasExplicitGapArg = true;
                }
            }
            if (TryGetArgDouble(args, out dv, "lid"))
            {
                if (CheckApplicableOrIgnore("lid", "盖深")) { _spec.Lid = dv; MarkPrefilled("Lid"); _explicitParams.Add("Lid"); }
            }
            if (TryGetArgDouble(args, out dv, "slot"))
            {
                if (CheckApplicableOrIgnore("slot", isMailer ? "背脊/双折间距" : "槽宽"))
                {
                    _spec.Slot = dv; MarkPrefilled("Slot"); _explicitParams.Add("Slot"); hasExplicitSlotArg = true;
                }
            }
            // Unify mailer bridge when caller updates only Gap (背脊) or only Slot (双折间距)
            if (isMailer)
            {
                if (hasExplicitGapArg && !hasExplicitSlotArg && _spec.Gap > 0)
                {
                    _spec.Slot = _spec.Gap;
                    _explicitParams.Add("Slot");
                }
                else if (hasExplicitSlotArg && !hasExplicitGapArg && _spec.Slot > 0)
                {
                    if (Math.Abs(_spec.Gap - 0.8) > 0.001 || _spec.Gap >= _spec.Board)
                        _spec.Gap = _spec.Slot;
                }
            }

            if (TryGetArgDouble(args, out dv, "wrap"))
            {
                if (CheckApplicableOrIgnore("wrap", "包边")) { _spec.Wrap = dv; MarkPrefilled("Wrap"); _explicitParams.Add("Wrap"); }
            }
            if (TryGetArgDouble(args, out dv, "hole"))
            {
                if (CheckApplicableOrIgnore("hole", "孔宽/提手孔")) { _spec.Hole = dv; MarkPrefilled("Hole"); _explicitParams.Add("Hole"); }
            }
            if (TryGetArgDouble(args, out dv, "lock"))
            {
                if (CheckApplicableOrIgnore("lock", "锁口")) { _spec.Lock = dv; MarkPrefilled("Lock"); _explicitParams.Add("Lock"); }
            }
            if (TryGetArgInt(args, out iv, "rows") && iv >= 1 && iv <= 20)
            {
                if (CheckApplicableOrIgnore("rows", "行数")) { _spec.Rows = iv; MarkPrefilled("Rows"); _explicitParams.Add("Rows"); }
            }
            if (TryGetArgInt(args, out iv, "cols") && iv >= 1 && iv <= 20)
            {
                if (CheckApplicableOrIgnore("cols", "列数")) { _spec.Cols = iv; MarkPrefilled("Cols"); _explicitParams.Add("Cols"); }
            }

            // Production craft controls: water-gap relief, oblong lock slot width, reverse crease
            if (TryGetArgBool(args, out bv, "enableRelief", "relief", "waterGapEnabled"))
            {
                if (CheckApplicableOrIgnore("enableRelief", "水口开关"))
                {
                    _spec.EnableRelief = bv; MarkPrefilled("EnableRelief"); _explicitParams.Add("EnableRelief");
                }
            }
            if (TryGetArgDouble(args, out dv, "reliefGap", "waterGap") && dv >= 0 && dv <= 8.0)
            {
                if (CheckApplicableOrIgnore("reliefGap", "水口宽度"))
                {
                    _spec.ReliefGap = dv;
                    if (dv > 0) _spec.EnableRelief = true;
                    MarkPrefilled("ReliefGap"); _explicitParams.Add("ReliefGap");
                }
            }
            if (TryGetArgDouble(args, out dv, "slotWidth", "lockSlotWidth") && dv >= 0 && dv <= 12.0)
            {
                if (CheckApplicableOrIgnore("slotWidth", "实体锁槽宽"))
                {
                    _spec.SlotWidth = dv; MarkPrefilled("SlotWidth"); _explicitParams.Add("SlotWidth");
                }
            }
            if (TryGetArgBool(args, out bv, "enableReverseCrease", "reverseCrease"))
            {
                if (CheckApplicableOrIgnore("enableReverseCrease", "反压线"))
                {
                    _spec.EnableReverseCrease = bv;
                    if (bv) _showReverseCreaseLayer = true;
                    MarkPrefilled("EnableReverseCrease"); _explicitParams.Add("EnableReverseCrease");
                }
            }

            // SLQMF mailer structural variables
            if (TryGetArgDouble(args, out dv, "foldFlap", "折边") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("foldFlap", "折边高度")) { _spec.FoldFlap = dv; MarkPrefilled("FoldFlap"); _explicitParams.Add("FoldFlap"); }
            }
            if (TryGetArgDouble(args, out dv, "tabH", "凸A") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("tabH", "锁扣凸A")) { _spec.TabH = dv; MarkPrefilled("TabH"); _explicitParams.Add("TabH"); }
            }
            if (TryGetArgDouble(args, out dv, "tabW", "凸B") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("tabW", "锁扣凸B")) { _spec.TabW = dv; MarkPrefilled("TabW"); _explicitParams.Add("TabW"); }
            }
            if (TryGetArgDouble(args, out dv, "sideEar", "侧耳") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("sideEar", "侧耳长度")) { _spec.SideEar = dv; MarkPrefilled("SideEar"); _explicitParams.Add("SideEar"); }
            }
            if (TryGetArgDouble(args, out dv, "lidEar", "盖耳") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("lidEar", "盖耳宽度")) { _spec.LidEar = dv; MarkPrefilled("LidEar"); _explicitParams.Add("LidEar"); }
            }
            if (TryGetArgDouble(args, out dv, "bevel", "斜距") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("bevel", "斜距")) { _spec.Bevel = dv; MarkPrefilled("Bevel"); _explicitParams.Add("Bevel"); }
            }

            // SLQMF folding carton & snap-lock bottom structural variables
            object topPosObj = FindArg(args, "topPanelPos", "盖子位置");
            if (topPosObj != null)
            {
                if (CheckApplicableOrIgnore("topPanelPos", "盖子位置"))
                {
                    _spec.TopPanelPos = ParsePanelPosArg(topPosObj, _spec.TopPanelPos, "上三", "3");
                    MarkPrefilled("TopPanelPos"); _explicitParams.Add("TopPanelPos");
                }
            }
            bool flipBottom = false;
            bool hasFlipBottom = TryGetArgBool(args, out flipBottom, "flipBottomLock") && flipBottom;
            object botPosObj = FindArg(args, "bottomMainPos", "底部大片位置");
            if (hasFlipBottom)
            {
                if (CheckApplicableOrIgnore("bottomMainPos", "底部大片位置"))
                {
                    _spec.BottomMainPos = (_spec.BottomMainPos == 1) ? 0 : 1;
                    MarkPrefilled("BottomMainPos"); _explicitParams.Add("BottomMainPos");
                }
            }
            else if (botPosObj != null)
            {
                if (CheckApplicableOrIgnore("bottomMainPos", "底部大片位置"))
                {
                    _spec.BottomMainPos = ParsePanelPosArg(botPosObj, _spec.BottomMainPos, "下三", "3");
                    MarkPrefilled("BottomMainPos"); _explicitParams.Add("BottomMainPos");
                }
            }
            object dblLockObj = FindArg(args, "bottomDoubleLock", "底部双插");
            if (dblLockObj != null)
            {
                if (CheckApplicableOrIgnore("bottomDoubleLock", "底部双插"))
                {
                    _spec.BottomDoubleLock = ParseTriStateArg(dblLockObj, _spec.BottomDoubleLock);
                    MarkPrefilled("BottomDoubleLock"); _explicitParams.Add("BottomDoubleLock");
                }
            }
            if (TryGetArgDouble(args, out dv, "lockSlit", "锁口") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("lockSlit", "锁口宽度")) { _spec.LockSlit = dv; MarkPrefilled("LockSlit"); _explicitParams.Add("LockSlit"); }
            }
            if (TryGetArgDouble(args, out dv, "footH", "插脚高") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("footH", "插脚高")) { _spec.FootH = dv; MarkPrefilled("FootH"); _explicitParams.Add("FootH"); }
            }
            if (TryGetArgDouble(args, out dv, "footW", "插脚宽") && dv >= 0)
            {
                if (CheckApplicableOrIgnore("footW", "插脚宽")) { _spec.FootW = dv; MarkPrefilled("FootW"); _explicitParams.Add("FootW"); }
            }

            // 7. Relative craft deltas & qualitative tightness adjustment
            if (TryGetArgDouble(args, out dv, "deltaReliefGap") && Math.Abs(dv) > 0.0001)
            {
                if (CheckApplicableOrIgnore("reliefGap", "水口增量"))
                {
                    double nextRg = Math.Round(Math.Max(0.5, Math.Min(8.0, _spec.EffectiveReliefGap + dv)), 2);
                    _spec.EnableRelief = true;
                    _spec.ReliefGap = nextRg;
                    MarkPrefilled("ReliefGap"); _explicitParams.Add("ReliefGap");
                }
            }
            if (TryGetArgDouble(args, out dv, "deltaSlotWidth") && Math.Abs(dv) > 0.0001)
            {
                if (CheckApplicableOrIgnore("slotWidth", "锁槽宽增量"))
                {
                    _spec.SlotWidth = Math.Round(Math.Max(0.8, Math.Min(12.0, _spec.EffectiveSlotWidth + dv)), 2);
                    MarkPrefilled("SlotWidth"); _explicitParams.Add("SlotWidth");
                }
            }
            if (TryGetArgDouble(args, out dv, "deltaLid") && Math.Abs(dv) > 0.0001)
            {
                if (CheckApplicableOrIgnore("lid", "盖深增量"))
                {
                    double curLid = _spec.Lid > 0 ? _spec.Lid : Math.Round(_spec.H * 0.6, 1);
                    _spec.Lid = Math.Round(Math.Max(5.0, Math.Min(_spec.H, curLid + dv)), 1);
                    MarkPrefilled("Lid"); _explicitParams.Add("Lid");
                }
            }
            if (TryGetArgDouble(args, out dv, "deltaTuck") && Math.Abs(dv) > 0.0001)
            {
                if (CheckApplicableOrIgnore("tuck", "插口增量"))
                {
                    _spec.Tuck = Math.Round(Math.Max(4.0, _spec.Tuck + dv), 1);
                    MarkPrefilled("Tuck"); _explicitParams.Add("Tuck");
                }
            }
            if (TryGetArgDouble(args, out dv, "deltaGlue") && Math.Abs(dv) > 0.0001)
            {
                if (CheckApplicableOrIgnore("glue", "糊口增量"))
                {
                    _spec.Glue = Math.Round(Math.Max(2.0, _spec.Glue + dv), 1);
                    MarkPrefilled("Glue"); _explicitParams.Add("Glue");
                }
            }
            string tightness = GetArgString(args, "lockTightness");
            if (!string.IsNullOrWhiteSpace(tightness))
            {
                ApplyLockTightnessAdjustment(tightness.Trim().ToLowerInvariant());
            }

            // 8. Window parameters (fixed top-lid vs front-face auto sizing!)
            bool hasWinW = TryGetArgDouble(args, out dv, "winW", "windowWidth");
            if (hasWinW && CheckApplicableOrIgnore("winW", "窗宽"))
            {
                _spec.WinW = Math.Max(0, dv); MarkPrefilled("WinW"); _explicitParams.Add("WinW"); explicitWindowSizeSet = true;
            }
            bool hasWinH = TryGetArgDouble(args, out dv, "winH", "windowHeight");
            if (hasWinH && CheckApplicableOrIgnore("winH", "窗高"))
            {
                _spec.WinH = Math.Max(0, dv); MarkPrefilled("WinH"); _explicitParams.Add("WinH"); explicitWindowSizeSet = true;
            }
            if (TryGetArgDouble(args, out dv, "deltaWinW") && Math.Abs(dv) > 0.0001 && CheckApplicableOrIgnore("winW", "窗宽增量"))
            {
                _spec.WinW = Math.Round(Math.Max(8.0, (_spec.WinW > 0 ? _spec.WinW : 40.0) + dv), 1);
                MarkPrefilled("WinW"); _explicitParams.Add("WinW"); explicitWindowSizeSet = true;
            }
            if (TryGetArgDouble(args, out dv, "deltaWinH") && Math.Abs(dv) > 0.0001 && CheckApplicableOrIgnore("winH", "窗高增量"))
            {
                _spec.WinH = Math.Round(Math.Max(8.0, (_spec.WinH > 0 ? _spec.WinH : 30.0) + dv), 1);
                MarkPrefilled("WinH"); _explicitParams.Add("WinH"); explicitWindowSizeSet = true;
            }
            if (TryGetArgDouble(args, out dv, "offsetX", "windowOffsetX") && CheckApplicableOrIgnore("offsetX", "开窗水平偏移"))
            {
                _spec.OffsetX = dv; MarkPrefilled("OffsetX"); _explicitParams.Add("OffsetX");
            }
            if (TryGetArgDouble(args, out dv, "offsetY", "windowOffsetY") && CheckApplicableOrIgnore("offsetY", "开窗垂直偏移"))
            {
                _spec.OffsetY = dv; MarkPrefilled("OffsetY"); _explicitParams.Add("OffsetY");
            }

            if (TryGetArgBool(args, out bv, "window", "hasWindow"))
            {
                if (bv)
                {
                    if (CheckApplicableOrIgnore("winW", "开窗") && _spec.WinW <= 0 && _spec.WinH <= 0)
                    {
                        double faceW, faceH;
                        ComputePrimaryWindowFaceSize(out faceW, out faceH);
                        double border = Math.Max(10.0, Math.Round(_spec.Board * 3.0 + 7.0, 1));
                        double safeW = Math.Max(8.0, Math.Round(Math.Min(faceW * 0.54, faceW - 2.0 * border), 1));
                        double safeH = Math.Max(8.0, Math.Round(Math.Min(faceH * 0.50, faceH - 2.0 * border), 1));
                        if (safeW >= faceW - 2.0) safeW = Math.Round(faceW * 0.5, 1);
                        if (safeH >= faceH - 2.0) safeH = Math.Round(faceH * 0.5, 1);
                        _spec.WinW = Math.Max(6.0, safeW);
                        _spec.WinH = Math.Max(6.0, safeH);
                        _spec.OffsetX = 0;
                        _spec.OffsetY = 0;
                        MarkPrefilled("WinW");
                        MarkPrefilled("WinH");
                    }
                }
                else
                {
                    _spec.WinW = 0;
                    _spec.WinH = 0;
                    _spec.OffsetX = 0;
                    _spec.OffsetY = 0;
                    _explicitParams.Remove("WinW");
                    _explicitParams.Remove("WinH");
                }
            }

            string custom = GetArgString(args, "custom", "customLines");
            if (custom != null)
            {
                _spec.Custom = custom;
                MarkPrefilled("Custom"); _explicitParams.Add("Custom");
            }

            // 9. Smart engineering auto-adaptation for non-explicit dependent params on dim/board/box change
            if (dimsChanged || boardChanged)
            {
                AdaptDependentParameters(explicitWindowSizeSet);
            }

            _isDirty = true;
            RebuildGeometry(true);

            // 10. Optional closed-loop auto-fix of craft warnings in one call
            bool doAutoFix = false;
            if (TryGetArgBool(args, out doAutoFix, "autoFixWarnings") && doAutoFix && IsValid && _checkReport != null && _checkReport.HasWarnings)
            {
                Dictionary<string, object> fixPatch = _checkReport.BuildAutoFixArgs(false, false);
                if (fixPatch.Count > 0)
                {
                    foreach (KeyValuePair<string, object> kv in fixPatch)
                    {
                        ApplySingleAutoFixKey(kv.Key, kv.Value);
                    }
                    RebuildGeometry(true);
                }
            }

            return switchedBox;
        }

        private bool CheckApplicableOrIgnore(string canonicalKey, string displayLabel)
        {
            if (_design == null || _design.IsParamApplicable(canonicalKey))
                return true;
            RecordIgnoredParam(canonicalKey, displayLabel);
            return false;
        }

        private void RecordIgnoredParam(string key, string label)
        {
            if (!_lastIgnoredParams.Contains(key))
                _lastIgnoredParams.Add(key);
            string detail = key + "（" + label + "）不适用于当前盒型 "
                + (_design != null ? (_design.Code + " " + _design.Name) : "");
            if (!_lastIgnoredParamDetails.Contains(detail))
                _lastIgnoredParamDetails.Add(detail);
        }

        private void ComputePrimaryWindowFaceSize(out double faceW, out double faceH)
        {
            double delta = _spec.Basis == 1 ? _spec.Board : (_spec.Basis == 2 ? -_spec.Board : 0.0);
            double effL = Math.Max(10.0, _spec.L + delta);
            double effW = Math.Max(10.0, _spec.W + delta);
            double effH = Math.Max(10.0, _spec.H + delta);
            faceW = effL;
            if (_design != null && _design.WindowOnTopLid)
                faceH = effW;
            else if (_design != null && !_design.SupportsHeight)
                faceH = effW;
            else
                faceH = effH;
        }

        private void AdaptDependentParameters(bool explicitWindowSizeSet)
        {
            if (_design == null || _spec == null) return;

            double t = Math.Max(0.0, _spec.Board);
            double delta = _spec.Basis == 1 ? t : (_spec.Basis == 2 ? -t : 0.0);
            double effL = Math.Max(10.0, _spec.L + delta);
            double effW = Math.Max(10.0, _spec.W + delta);
            double effH = Math.Max(10.0, _spec.H + delta);
            DielineStyleId f = _design.Family;
            bool isMailer = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return;
            bool isCarton = f == DielineStyleId.Reverse || f == DielineStyleId.Straight || f == DielineStyleId.Lock || f == DielineStyleId.Hanger || f == DielineStyleId.Handle || f == DielineStyleId.Tissue;

            if (isCarton)
            {
                if (!_explicitParams.Contains("Glue") && _spec.Glue >= Math.Min(effL, effW) - 1.0)
                {
                    double nextG = Math.Round(Math.Max(2.0, Math.Min(15.0, Math.Min(effL, effW) * 0.35)), 1);
                    if (nextG < Math.Min(effL, effW))
                    {
                        _spec.Glue = nextG;
                        _lastAdaptedParams.Add("糊口自动适配为 " + DielineNet.FormatMm(nextG) + " mm");
                    }
                }
                if (_design.Id != 71 && _design.Id != 72 && f != DielineStyleId.Handle)
                {
                    double maxTuck = (_design.IsLockBottomBox ? effH : effH * 0.5) - 1.5;
                    if (!_explicitParams.Contains("Tuck") && maxTuck >= 4.0 && _spec.Tuck >= maxTuck)
                    {
                        double nextTuck = Math.Round(Math.Max(4.0, Math.Min(maxTuck, effH * 0.32)), 1);
                        _spec.Tuck = nextTuck;
                        _lastAdaptedParams.Add("插舌自动适配为 " + DielineNet.FormatMm(nextTuck) + " mm");
                    }
                    double maxRad = Math.Min(_spec.Tuck, effL * 0.24);
                    if (!_explicitParams.Contains("Radius") && _spec.Radius > maxRad)
                    {
                        _spec.Radius = Math.Round(Math.Max(0.0, maxRad), 1);
                    }
                    double maxFinger = Math.Min(effL * 0.72, effH * 0.75) - 1.0;
                    if (!_explicitParams.Contains("Finger") && _spec.Finger >= maxFinger)
                    {
                        _spec.Finger = maxFinger >= 8.0 ? Math.Round(Math.Min(16.0, maxFinger * 0.75), 1) : 0.0;
                        _lastAdaptedParams.Add("指扣自动适配为 " + DielineNet.FormatMm(_spec.Finger) + " mm");
                    }
                    double effLock = _spec.LockSlit > 0 ? _spec.LockSlit : _spec.Lock;
                    if (!_explicitParams.Contains("Lock") && !_explicitParams.Contains("LockSlit") && effLock >= effL / 3.0 - 0.5)
                    {
                        double nextLock = Math.Round(Math.Max(2.0, effL * 0.22), 1);
                        _spec.Lock = nextLock;
                        if (_spec.LockSlit > 0) _spec.LockSlit = nextLock;
                        _lastAdaptedParams.Add("锁口自动适配为 " + DielineNet.FormatMm(nextLock) + " mm");
                    }
                    if (!_explicitParams.Contains("Ear") && _spec.Ear > effL * 0.48)
                    {
                        _spec.Ear = 0;
                    }
                }
                if (_design.IsSnapLockBottom)
                {
                    if (!_explicitParams.Contains("FootW") && _spec.FootW > 0 && (_spec.FootW > effW * 0.48 || _spec.FootW >= effL * 0.40))
                        _spec.FootW = 0;
                    if (!_explicitParams.Contains("FootH") && _spec.FootH > 0 && _spec.FootH > effW * 0.42)
                        _spec.FootH = 0;
                }
                if (f == DielineStyleId.Handle && !_explicitParams.Contains("Hole") && _spec.Hole >= effL * 0.76)
                {
                    double nextHole = Math.Round(Math.Max(16.0, effL * 0.58), 1);
                    _spec.Hole = nextHole;
                    _lastAdaptedParams.Add("提手孔宽自动适配为 " + DielineNet.FormatMm(nextHole) + " mm");
                }
                if (f == DielineStyleId.Hanger && !_explicitParams.Contains("Hole") && _spec.Hole >= effL * 0.72)
                {
                    double sideFactor = _design.Id == 70 ? 0.24 : ((_design.Id == 74 || _design.Id == 75) ? 0.46 : 0.0);
                    double maxH = Math.Max(8.0, effL * (1.0 - sideFactor) - 4.0);
                    _spec.Hole = Math.Round(Math.Min(28.0, maxH * 0.75), 1);
                }
            }
            else if (isMailer)
            {
                if (!_explicitParams.Contains("Slot") && !_explicitParams.Contains("Gap"))
                {
                    double curBridge = DielineSpec.ResolveMailerBridgeInput(_spec.Slot, _spec.Gap, t, effH);
                    double minNeed = Math.Max(t, Math.Max(2.0, Math.Round(t * 1.5, 1)));
                    double maxAllow = Math.Max(t, Math.Round(effH * 0.42, 1));
                    if (curBridge < t || curBridge < minNeed * 0.9 || curBridge >= effH * 0.44)
                    {
                        double nextSlot = Math.Round(Math.Min(maxAllow, minNeed), 1);
                        if (nextSlot >= t && nextSlot > 0 && nextSlot < effH * 0.45)
                        {
                            _spec.Slot = nextSlot;
                            if (Math.Abs(_spec.Gap - 0.8) > 0.001) _spec.Gap = nextSlot;
                            _lastAdaptedParams.Add("双折间距自动适配为 " + DielineNet.FormatMm(nextSlot) + " mm");
                        }
                    }
                }
                if (!_explicitParams.Contains("Tuck") && _spec.Tuck >= effW * 0.43)
                {
                    double nextTuck = Math.Round(Math.Max(8.0, effW * 0.30), 1);
                    _spec.Tuck = nextTuck;
                    _lastAdaptedParams.Add("插舌自动适配为 " + DielineNet.FormatMm(nextTuck) + " mm");
                }
                double maxRad = Math.Min(_spec.Tuck, Math.Min(effH * 0.55, effW * 0.24));
                if (!_explicitParams.Contains("Radius") && _spec.Radius > maxRad)
                {
                    _spec.Radius = Math.Round(Math.Max(0.0, maxRad), 1);
                }
                double effSw = _spec.EffectiveSlotWidth;
                if (!_explicitParams.Contains("Finger") && (_spec.Finger * 0.5 + 2.0 * effSw >= effH * 0.90 || _spec.Finger >= effL * 0.32))
                {
                    double maxF = Math.Min(effL * 0.30, (effH * 0.85 - 2.0 * effSw) * 2.0);
                    _spec.Finger = maxF >= 6.0 ? Math.Round(Math.Min(16.0, maxF), 1) : 0.0;
                }
                if (!_explicitParams.Contains("FoldFlap") && _spec.FoldFlap > 0 && _spec.FoldFlap > effH * 1.1) _spec.FoldFlap = 0;
                if (!_explicitParams.Contains("LidEar") && _spec.LidEar > 0 && _spec.LidEar > effH * 1.1) _spec.LidEar = 0;
                if (!_explicitParams.Contains("SideEar") && _spec.SideEar > 0 && _spec.SideEar > effW * 0.44) _spec.SideEar = 0;
                if (!_explicitParams.Contains("TabW") && _spec.TabW > 0 && _spec.TabW > effW * 0.70) _spec.TabW = 0;
                if (!_explicitParams.Contains("Bevel") && _spec.Bevel > 0 && _spec.Bevel > effW * 0.33) _spec.Bevel = 0;
                if (_design.Id == 220 && !_explicitParams.Contains("Hole") && _spec.Hole >= effL * 0.65)
                {
                    _spec.Hole = Math.Round(Math.Max(40.0, effL * 0.45), 1);
                }
            }
            else if (f == DielineStyleId.Case || f == DielineStyleId.HalfCase)
            {
                if (!_explicitParams.Contains("Glue") && _spec.Glue >= Math.Min(effL, effW) - 1.0)
                    _spec.Glue = Math.Round(Math.Max(2.0, Math.Min(effL, effW) * 0.30), 1);
                if (!_explicitParams.Contains("Slot") && (_spec.Slot < t || _spec.Slot >= effW / 3.0 - 0.5))
                {
                    double nextSlot = Math.Round(Math.Max(Math.Max(2.0, t), Math.Min(effW * 0.25, t * 2.0)), 1);
                    if (nextSlot < effW / 3.0) _spec.Slot = nextSlot;
                }
            }
            else if (f == DielineStyleId.LidBase || f == DielineStyleId.Book || f == DielineStyleId.Drawer || f == DielineStyleId.Tray || f == DielineStyleId.Display)
            {
                if (!_explicitParams.Contains("Glue") && _spec.Glue >= effL * 0.44)
                {
                    _spec.Glue = Math.Round(Math.Max(2.0, effL * 0.30), 1);
                    _lastAdaptedParams.Add("糊耳自动适配为 " + DielineNet.FormatMm(_spec.Glue) + " mm");
                }
                if (f == DielineStyleId.LidBase)
                {
                    if (!_explicitParams.Contains("Lid") && _spec.Lid > 0 && (_spec.Lid > effH || _spec.Lid < 5.0))
                        _spec.Lid = 0;
                    double effLid = _spec.Lid > 0 ? _spec.Lid : effH * 0.6;
                    if (!_explicitParams.Contains("Finger") && _spec.Finger >= Math.Min(effL * 0.78, effLid * 1.55))
                        _spec.Finger = Math.Min(effL * 0.7, effLid * 1.4) >= 8.0 ? Math.Round(Math.Min(16.0, effLid * 1.2), 1) : 0.0;
                }
                if (f == DielineStyleId.Book && !_explicitParams.Contains("Wrap") && _spec.Wrap >= Math.Min(effL, effW) * 0.45)
                {
                    _spec.Wrap = Math.Round(Math.Max(3.0, Math.Min(effL, effW) * 0.30), 1);
                }
            }
            else if (f == DielineStyleId.Bag)
            {
                if (!_explicitParams.Contains("Glue") && _spec.Glue >= effW - 1.0)
                    _spec.Glue = Math.Round(Math.Max(2.0, effW * 0.35), 1);
                if (!_explicitParams.Contains("Wrap") && _spec.Wrap >= effH * 0.46)
                    _spec.Wrap = Math.Round(Math.Max(4.0, effH * 0.30), 1);
            }

            // Auto-adapt active window if dimensions shrank so the old window no longer fits safely!
            if (!explicitWindowSizeSet && _spec.WinW > 0 && _spec.WinH > 0 && _design.SupportsWindow)
            {
                double faceW, faceH;
                ComputePrimaryWindowFaceSize(out faceW, out faceH);
                double border = Math.Max(8.0, Math.Round(t * 3.0 + 6.0, 1));
                double marginX = (faceW - _spec.WinW) * 0.5 - Math.Abs(_spec.OffsetX);
                double marginY = (faceH - _spec.WinH) * 0.5 - Math.Abs(_spec.OffsetY);
                if (marginX < 2.0 || marginY < 2.0)
                {
                    _spec.OffsetX = 0;
                    _spec.OffsetY = 0;
                    double maxW = Math.Round(faceW - 2.0 * border, 1);
                    double maxH = Math.Round(faceH - 2.0 * border, 1);
                    if (maxW < 10.0) maxW = Math.Round(faceW - 6.0, 1);
                    if (maxH < 10.0) maxH = Math.Round(faceH - 6.0, 1);
                    if (maxW >= 8.0 && maxH >= 8.0)
                    {
                        _spec.WinW = Math.Min(_spec.WinW, maxW);
                        _spec.WinH = Math.Min(_spec.WinH, maxH);
                        _lastAdaptedParams.Add("尺寸缩小后开窗自动缩放至 " + DielineNet.FormatMm(_spec.WinW) + "×" + DielineNet.FormatMm(_spec.WinH) + " mm");
                    }
                    else
                    {
                        _spec.WinW = 0;
                        _spec.WinH = 0;
                        _lastAdaptedParams.Add("缩放后盒面过小，已自动关闭开窗避免几何冲突");
                    }
                }
            }
        }

        private void ApplyLockTightnessAdjustment(string mode)
        {
            bool tighter = mode.Contains("tight") || mode.Contains("紧");
            bool looser = mode.Contains("loos") || mode.Contains("松");
            if (!tighter && !looser) return;

            DielineStyleId f = _design.Family;
            bool isMailer = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return;
            if (isMailer && _design.HasDoubleWallRollOver)
            {
                double curSw = _spec.EffectiveSlotWidth;
                double minSw = Math.Max(1.2, Math.Round(_spec.Board * 1.15, 2));
                double nextSw = tighter ? Math.Max(minSw, Math.Round(curSw - 0.4, 2)) : Math.Min(12.0, Math.Round(curSw + 0.5, 2));
                _spec.SlotWidth = nextSw;
                MarkPrefilled("SlotWidth"); _explicitParams.Add("SlotWidth");
                _lastAdaptedParams.Add("实体锁槽宽" + (tighter ? "收紧" : "放宽") + "至 " + DielineNet.FormatMm(nextSw) + " mm");
            }
            else if (_design.IsSnapLockBottom)
            {
                double curFw = _spec.EffectiveFootW;
                double maxFw = Math.Max(6.0, Math.Round(_spec.W * 0.45, 1));
                double nextFw = tighter ? Math.Min(maxFw, Math.Round(curFw * 1.15, 1)) : Math.Max(6.0, Math.Round(curFw * 0.85, 1));
                _spec.FootW = nextFw;
                MarkPrefilled("FootW"); _explicitParams.Add("FootW");
                _lastAdaptedParams.Add("锁底插脚宽" + (tighter ? "加紧" : "放松") + "至 " + DielineNet.FormatMm(nextFw) + " mm");
            }
            else if (_design.Id == 39 || _design.Id == 213 || _design.Id == 202 || _design.Id == 37 || _design.Id == 38)
            {
                double nextGap = tighter ? Math.Max(0.3, Math.Round(_spec.Gap - 0.2, 2)) : Math.Min(2.5, Math.Round(_spec.Gap + 0.3, 2));
                _spec.Gap = nextGap;
                MarkPrefilled("Gap"); _explicitParams.Add("Gap");
                _lastAdaptedParams.Add("配合间隙" + (tighter ? "收紧" : "放宽") + "至 " + DielineNet.FormatMm(nextGap) + " mm");
            }
            else if (_design.IsParamApplicable("lockSlit"))
            {
                double curSlit = _spec.EffectiveLockSlit;
                double maxSlit = Math.Max(4.0, Math.Round(_spec.L * 0.28, 1));
                double nextSlit = tighter ? Math.Min(maxSlit, Math.Round(curSlit + 2.0, 1)) : Math.Max(4.0, Math.Round(curSlit - 2.0, 1));
                _spec.LockSlit = nextSlit;
                _spec.Lock = nextSlit;
                MarkPrefilled("LockSlit"); _explicitParams.Add("LockSlit");
                _lastAdaptedParams.Add("锁口" + (tighter ? "加紧" : "放松") + "至 " + DielineNet.FormatMm(nextSlit) + " mm");
            }
        }

        private void ApplySingleAutoFixKey(string key, object val)
        {
            if (string.IsNullOrEmpty(key) || val == null) return;
            string k = key.Trim().ToLowerInvariant();
            double dv;
            int iv;
            bool bv;
            if (k == "enablerelief" && OutputPathGuard.TryConvertBool(val, out bv)) { _spec.EnableRelief = bv; _lastAdaptedParams.Add("自动开启水口"); }
            else if (k == "reliefgap" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.EnableRelief = true; _spec.ReliefGap = dv; _lastAdaptedParams.Add("水口自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "slotwidth" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.SlotWidth = dv; _lastAdaptedParams.Add("锁槽宽自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "slot" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Slot = dv; if (Math.Abs(_spec.Gap - 0.8) > 0.001) _spec.Gap = dv; _lastAdaptedParams.Add("双折间距自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "bottomdoublelock" && OutputPathGuard.TryConvertInt(val, out iv)) { _spec.BottomDoubleLock = iv; _lastAdaptedParams.Add("底部双插自动设为是"); }
            else if (k == "footw" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.FootW = dv; _lastAdaptedParams.Add("插脚宽自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "foldflap" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.FoldFlap = dv; _lastAdaptedParams.Add("折边自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "lidear" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.LidEar = dv; _lastAdaptedParams.Add("盖耳自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "tuck" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Tuck = dv; _lastAdaptedParams.Add("插舌自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "glue" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Glue = dv; _lastAdaptedParams.Add("糊口自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "gap" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Gap = dv; _lastAdaptedParams.Add("配合间隙自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "lid" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Lid = dv; _lastAdaptedParams.Add("盖深自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "hole" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.Hole = dv; _lastAdaptedParams.Add("提手孔宽自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "winw" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.WinW = dv; _lastAdaptedParams.Add("窗宽自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
            else if (k == "winh" && OutputPathGuard.TryConvertDouble(val, out dv)) { _spec.WinH = dv; _lastAdaptedParams.Add("窗高自动修正为 " + DielineNet.FormatMm(dv) + " mm"); }
        }

        private static int ParseBoardStepArg(object raw)
        {
            if (raw == null) return 0;
            int iv;
            if (OutputPathGuard.TryConvertInt(raw, out iv)) return iv;
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s.Contains("thick") || s.Contains("up") || s.Contains("厚") || s == "+") return 1;
            if (s.Contains("thin") || s.Contains("down") || s.Contains("薄") || s == "-") return -1;
            return 0;
        }

        private void ApplyDefaultsInternal(Dictionary<string, object> defaults, bool notify)
        {
            if (defaults == null)
                return;

            double dv;
            int iv;
            bool bv;

            string mat = GetArgString(defaults, "material");
            if (!string.IsNullOrWhiteSpace(mat))
            {
                PaperPreset preset;
                if (PaperPreset.TryResolve(mat, out preset))
                    _spec.Board = preset.ThicknessMm;
            }
            if (TryGetArgDouble(defaults, out dv, "board", "thickness") && dv >= 0 && dv <= 10)
                _spec.Board = dv;
            if (TryGetArgInt(defaults, out iv, "basis") && iv >= 0 && iv <= 2)
                _spec.Basis = iv;
            if (TryGetArgBool(defaults, out bv, "enableRelief"))
                _spec.EnableRelief = bv;
            if (TryGetArgDouble(defaults, out dv, "reliefGap") && dv >= 0 && dv <= 8.0)
                _spec.ReliefGap = dv;
            if (TryGetArgDouble(defaults, out dv, "slotWidth") && dv >= 0 && dv <= 12.0)
                _spec.SlotWidth = dv;
            if (TryGetArgBool(defaults, out bv, "enableReverseCrease"))
                _spec.EnableReverseCrease = bv;

            if (TryGetArgBool(defaults, out bv, "exportSvg")) _exportSvg = bv;
            if (TryGetArgBool(defaults, out bv, "exportDxf")) _exportDxf = bv;
            if (TryGetArgBool(defaults, out bv, "exportPdf")) _exportPdf = bv;
            if (TryGetArgBool(defaults, out bv, "exportCheckSvg")) _exportCheckSvg = bv;
            if (TryGetArgBool(defaults, out bv, "exportWorkOrder")) _exportWorkOrder = bv;
            if (!_exportSvg && !_exportDxf && !_exportPdf)
            {
                _exportSvg = true; _exportDxf = true; _exportPdf = true;
            }
            SyncExportFormatIndex();

            if (TryGetArgBool(defaults, out bv, "showDimensions")) _showDimensions = bv;
            if (TryGetArgBool(defaults, out bv, "keepDimensionsOnSwitch")) _keepDimensionsOnSwitch = bv;

            if (notify)
            {
                RebuildGeometry(true);
                if (_view != null)
                    RunOnUi(delegate { _view.ReloadFromSession(false); });
            }
        }

        private void SyncExportFormatIndex()
        {
            if (_exportSvg && _exportDxf && _exportPdf) _exportFormatIndex = 0;
            else if (_exportSvg && !_exportDxf && !_exportPdf) _exportFormatIndex = 1;
            else if (!_exportSvg && _exportDxf && !_exportPdf) _exportFormatIndex = 2;
            else if (!_exportSvg && !_exportDxf && _exportPdf) _exportFormatIndex = 3;
            else _exportFormatIndex = 0;
        }

        private Dictionary<string, object> BuildResultData()
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["taskId"] = TaskId;
            data["boxId"] = _design != null ? _design.Id : 1;
            data["boxCode"] = _design != null ? _design.Code : "HX1";
            data["boxName"] = _design != null ? _design.Name : "";
            data["length"] = _spec != null ? _spec.L : 0;
            data["width"] = _spec != null ? _spec.W : 0;
            data["height"] = _spec != null ? _spec.H : 0;
            data["thickness"] = _spec != null ? _spec.Board : 0;
            int matIdx = _spec != null ? PaperPreset.FindIndexByThickness(_spec.Board) : 0;
            data["material"] = matIdx > 0 && matIdx < PaperPreset.All.Length ? PaperPreset.All[matIdx].Name : "自定义";
            data["basis"] = _spec != null ? _spec.Basis : 0;
            data["basisLabel"] = DielineSpec.GetBasisDisplayName(_spec != null ? _spec.Basis : 0);
            data["enableRelief"] = _spec != null ? _spec.EnableRelief : true;
            data["reliefGap"] = _spec != null ? Math.Round(_spec.ReliefGap, 2) : 0.0;
            data["effectiveReliefGap"] = _spec != null ? Math.Round(_spec.EffectiveReliefGap, 2) : 0.0;
            data["slotWidth"] = _spec != null ? Math.Round(_spec.SlotWidth, 2) : 0.0;
            data["effectiveSlotWidth"] = _spec != null ? Math.Round(_spec.EffectiveSlotWidth, 2) : 0.0;
            data["enableReverseCrease"] = _spec != null ? _spec.EnableReverseCrease : false;

            if (_spec != null)
            {
                double inL, inW, inH, cL, cW, cH, outL, outW, outH;
                _spec.ComputeDimensionEnvelope(out inL, out inW, out inH, out cL, out cW, out cH, out outL, out outW, out outH);
                data["effectiveInnerL"] = inL;
                data["effectiveInnerW"] = inW;
                data["effectiveInnerH"] = inH;
                data["effectiveCenterL"] = cL;
                data["effectiveCenterW"] = cW;
                data["effectiveCenterH"] = cH;
                data["effectiveOuterL"] = outL;
                data["effectiveOuterW"] = outW;
                data["effectiveOuterH"] = outH;

                bool isMailer = _design != null && (_design.Family == DielineStyleId.Mailer || _design.Family == DielineStyleId.MailerLock || _design.Family == DielineStyleId.Return);
                if (isMailer)
                {
                    data["slot"] = Math.Round(_spec.Slot, 2);
                    data["foldFlap"] = Math.Round(_spec.EffectiveFoldFlap, 2);
                    data["tabH"] = Math.Round(_spec.EffectiveTabH, 2);
                    data["tabW"] = Math.Round(_spec.EffectiveTabW, 2);
                    data["sideEar"] = Math.Round(_spec.EffectiveSideEar, 2);
                    data["lidEar"] = Math.Round(_spec.EffectiveLidEar, 2);
                    data["bevel"] = Math.Round(_spec.EffectiveBevel, 2);
                }
                if (_design != null && _design.SupportsPanelPositions && _design.Id != 71 && _design.Id != 72)
                {
                    data["topPanelPos"] = _spec.TopPanelPos;
                    data["lockSlit"] = Math.Round(_spec.EffectiveLockSlit, 2);
                }
                if (_design != null && _design.IsSnapLockBottom)
                {
                    data["bottomMainPos"] = _spec.BottomMainPos;
                    data["bottomDoubleLock"] = _spec.BottomDoubleLock;
                    data["footH"] = Math.Round(_spec.EffectiveFootH, 2);
                    data["footW"] = Math.Round(_spec.EffectiveFootW, 2);
                }
                if (_design != null && _design.HasGlueFlap)
                {
                    data["glue"] = Math.Round(_spec.Glue, 2);
                }
                if (_design != null && _design.IsParamApplicable("tuck"))
                {
                    data["tuck"] = Math.Round(_spec.Tuck, 2);
                }
                if (_design != null && _design.IsParamApplicable("gap") && !isMailer)
                {
                    data["gap"] = Math.Round(_spec.Gap, 2);
                }
                if (_design != null && _design.IsParamApplicable("lid"))
                {
                    data["lid"] = Math.Round(_spec.Lid > 0 ? _spec.Lid : _spec.H * 0.6, 2);
                }
                if (_design != null && _design.IsParamApplicable("hole"))
                {
                    data["hole"] = Math.Round(_spec.Hole, 2);
                }
                if (_design != null && _design.SupportsWindow && _spec.WinW > 0 && _spec.WinH > 0)
                {
                    data["winW"] = Math.Round(_spec.WinW, 2);
                    data["winH"] = Math.Round(_spec.WinH, 2);
                    data["offsetX"] = Math.Round(_spec.OffsetX, 2);
                    data["offsetY"] = Math.Round(_spec.OffsetY, 2);
                }
                if (_design != null && _design.IsTubularCarton && _design.SupportsHeight)
                {
                    int oMode = DielineSpec.DetectTubularOrientationMode(_spec.L, _spec.W, _spec.H);
                    data["lockBottomFace"] = DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm";
                    data["bottomOrientation"] = oMode == 0 ? "standing" : (oMode == 1 ? "landscape" : "flat");
                    data["bottomOrientationLabel"] = DielineSpec.GetTubularOrientationLabel(oMode);
                }
            }

            data["applicableParams"] = _design != null ? new List<string>(_design.GetApplicableParamKeys()) : new List<string>();
            data["ignoredParams"] = new List<string>(_lastIgnoredParams);
            data["ignoredParamDetails"] = new List<string>(_lastIgnoredParamDetails);
            data["adaptedParams"] = new List<string>(_lastAdaptedParams);
            data["boxProfile"] = _design != null && _design.Profile != null ? _design.Profile.ToDictionary() : new Dictionary<string, object>();

            data["valid"] = IsValid;
            if (_net != null)
            {
                data["cutLengthMm"] = Math.Round(_net.CutLength, 1);
                data["foldLengthMm"] = Math.Round(_net.FoldLength, 1);
                data["reverseFoldLengthMm"] = Math.Round(_net.ReverseFoldLength, 1);
                data["sheetW"] = Math.Round(_net.Width, 2);
                data["sheetH"] = Math.Round(_net.Height, 2);
                data["partCount"] = _net.Parts.Count;
            }
            if (_checkReport != null && _checkReport.HasWarnings)
            {
                data["warnings"] = _checkReport.Issues
                    .Where(i => i.Severity == DielineIssueSeverity.Warning)
                    .Select(i => i.Message)
                    .ToList();
            }
            else
            {
                data["warnings"] = new List<string>();
            }
            data["structuredWarnings"] = _checkReport != null ? _checkReport.ToIssueDictionaries(false) : new List<Dictionary<string, object>>();
            data["autoFixableCount"] = _checkReport != null ? _checkReport.GetAutoFixableIssues().Count : 0;
            data["missingFields"] = new List<string>(_missingFields);
            data["disclaimer"] = DielineCatalog.SamplingDisclaimer;
            return data;
        }

        public Dictionary<string, object> BuildLiveUiSnapshot()
        {
            Dictionary<string, object> snap = BuildResultData();
            snap["boxGroup"] = _design != null ? _design.Group : "";
            snap["catalogCount"] = DielineCatalog.Count;
            snap["basisLabel"] = DielineSpec.GetBasisDisplayName(_spec != null ? _spec.Basis : 0);
            snap["activePartIndex"] = _activePartIndex;
            snap["activePart"] = (_net != null && _activePartIndex >= 0 && _activePartIndex < _net.Parts.Count)
                ? _net.Parts[_activePartIndex].Name
                : "全部";
            snap["zoom"] = Math.Round(_zoom, 2);
            snap["showDimensions"] = _showDimensions;
            snap["showPartLabels"] = _showPartLabels;
            snap["activeHighlight"] = ActiveHighlightParamKey;
            snap["activeSegment"] = ActiveSegment;
            snap["isParamsPanelOpen"] = _isParamsPanelOpen;
            snap["isLibraryOpen"] = _isLibraryOpen;
            snap["libraryScope"] = LibraryScope;
            snap["libraryCategory"] = LibraryCategory;
            snap["libraryFilter"] = LibrarySearchQuery;
            snap["keepDimensionsOnSwitch"] = _keepDimensionsOnSwitch;
            snap["lastError"] = LastError;
            snap["outputRoot"] = OutputRoot ?? "";
            snap["lastOutputDir"] = LastOutputDir ?? "";
            return snap;
        }

        public DielineDesignSnapshot BuildDesignSnapshot(int blueprintMaxEdgePx = 1280)
        {
            if (_spec == null)
                return DielineDesignSnapshot.Empty("当前包装刀线尚未初始化。");
            if (!IsValid || _net == null)
                return DielineDesignSnapshot.Empty(string.IsNullOrEmpty(_lastError) ? "当前包装刀线参数未通过几何校验。" : _lastError);

            return BuildDesignSnapshotCore(_spec, _design, _net, Title, TaskId, blueprintMaxEdgePx);
        }

        public static DielineDesignSnapshot BuildDesignSnapshotFromSpec(
            DielineSpec spec,
            string sourceTabTitle = null,
            string sourceTaskId = null,
            int blueprintMaxEdgePx = 1280)
        {
            if (spec == null)
                return DielineDesignSnapshot.Empty("刀线参数对象为空。");

            DielineSpec copy = spec.Clone();
            DielineDesign design = DielineCatalog.Get(copy.Id);
            copy.Style = design.Family;

            DielineNet net;
            string err;
            if (!DielineNet.TryBuild(copy, out net, out err) || net == null)
                return DielineDesignSnapshot.Empty(string.IsNullOrWhiteSpace(err) ? "刀线几何构建失败。" : err);

            string title = !string.IsNullOrWhiteSpace(sourceTabTitle) ? sourceTabTitle.Trim() : design.Title;
            return BuildDesignSnapshotCore(copy, design, net, title, sourceTaskId ?? "", blueprintMaxEdgePx);
        }

        public static DielineDesignSnapshot BuildDesignSnapshotFromJson(string json, int blueprintMaxEdgePx = 1280)
        {
            if (string.IsNullOrWhiteSpace(json))
                return DielineDesignSnapshot.Empty("刀线 JSON 内容为空。");
            try
            {
                DielineSpec spec = DielineExporter.DeserializeSpecJson(json);
                DielineDesign design = DielineCatalog.Get(spec.Id);
                return BuildDesignSnapshotFromSpec(spec, design.Code + " " + design.Name + " (JSON)", "", blueprintMaxEdgePx);
            }
            catch (Exception ex)
            {
                return DielineDesignSnapshot.Empty("解析刀线 JSON 失败：" + ex.Message);
            }
        }

        private static DielineDesignSnapshot BuildDesignSnapshotCore(
            DielineSpec spec,
            DielineDesign design,
            DielineNet net,
            string sourceTabTitle,
            string sourceTaskId,
            int blueprintMaxEdgePx)
        {
            DielineDesign effectiveDesign = design ?? DielineCatalog.Get(spec.Id);

            // 1. Compute exact bounding box across all active layer paths
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            for (int pi = 0; pi < net.Parts.Count; pi++)
            {
                DielinePart part = net.Parts[pi];
                for (int layer = 0; layer < DielineExporter.LayerCount; layer++)
                {
                    List<DielinePath> paths = part.GetPaths(layer);
                    for (int k = 0; k < paths.Count; k++)
                    {
                        DielinePath path = paths[k];
                        for (int j = 0; j < path.Count; j++)
                        {
                            Point pt = path[j];
                            if (pt.X < minX) minX = pt.X;
                            if (pt.Y < minY) minY = pt.Y;
                            if (pt.X > maxX) maxX = pt.X;
                            if (pt.Y > maxY) maxY = pt.Y;
                        }
                    }
                }
            }

            if (double.IsInfinity(minX) || double.IsInfinity(minY) || maxX <= minX || maxY <= minY)
            {
                minX = 0.0;
                minY = 0.0;
                maxX = Math.Max(1.0, net.Width);
                maxY = Math.Max(1.0, net.Height);
            }

            double offsetX = minX;
            double offsetY = minY;
            double flatW = Math.Round(Math.Max(1.0, maxX - minX), 3);
            double flatH = Math.Round(Math.Max(1.0, maxY - minY), 3);

            // 2. Flatten all 5 vector layers into normalized DielineSegmentDto coordinates (0..flatW, 0..flatH)
            List<DielineSegmentDto> segments = new List<DielineSegmentDto>();
            for (int pi = 0; pi < net.Parts.Count; pi++)
            {
                DielinePart part = net.Parts[pi];
                for (int layer = 0; layer < DielineExporter.LayerCount; layer++)
                {
                    List<DielinePath> paths = part.GetPaths(layer);
                    for (int k = 0; k < paths.Count; k++)
                    {
                        DielinePath path = paths[k];
                        if (path == null || path.Count < 2)
                            continue;
                        for (int j = 0; j < path.Count - 1; j++)
                        {
                            AppendNormalizedSegment(segments, path[j], path[j + 1], offsetX, offsetY, layer);
                        }
                        if (path.Closed && path.Count >= 3)
                        {
                            AppendNormalizedSegment(segments, path[path.Count - 1], path[0], offsetX, offsetY, layer);
                        }
                    }
                }
            }

            // 3. Estimate accurate panel zones for packaging artwork placement
            List<DielinePanelZone> zones = BuildPanelZones(spec, effectiveDesign, net, offsetX, offsetY, flatW, flatH);

            int paperIdx = PaperPreset.FindIndexByThickness(spec.Board);
            string paperName = paperIdx > 0 ? PaperPreset.All[paperIdx].Name : ("自定义 " + DielineNet.FormatMm(spec.Board) + "mm");

            DielineDesignSnapshot snap = new DielineDesignSnapshot();
            snap.HasDieline = true;
            snap.SourceTabTitle = !string.IsNullOrWhiteSpace(sourceTabTitle) ? sourceTabTitle : effectiveDesign.Title;
            snap.SourceTaskId = sourceTaskId ?? "";
            snap.BoxId = effectiveDesign.Id;
            snap.BoxCode = effectiveDesign.Code ?? "";
            snap.BoxName = effectiveDesign.Name ?? "";
            snap.Category = effectiveDesign.Group ?? "";
            snap.StyleFamily = effectiveDesign.Family.ToString();
            snap.LengthMm = Math.Round(spec.L, 2);
            snap.WidthMm = Math.Round(spec.W, 2);
            snap.HeightMm = Math.Round(spec.H, 2);
            snap.PaperThicknessMm = Math.Round(spec.Board, 2);
            snap.PaperName = paperName;
            snap.SizeBasisName = DielineSpec.GetBasisDisplayName(spec.Basis);
            snap.FlatWidthMm = flatW;
            snap.FlatHeightMm = flatH;
            snap.OffsetXMm = Math.Round(offsetX, 3);
            snap.OffsetYMm = Math.Round(offsetY, 3);
            snap.SpecJson = DielineExporter.SerializeSpecJson(spec);
            snap.Segments = segments;
            snap.PanelZones = zones;
            snap.BlueprintPngBytes = RenderBlueprintPngBytes(snap, blueprintMaxEdgePx);
            return snap;
        }

        private static void AppendNormalizedSegment(
            List<DielineSegmentDto> list,
            Point a,
            Point b,
            double offsetX,
            double offsetY,
            int layer)
        {
            double x1 = Math.Round(a.X - offsetX, 4);
            double y1 = Math.Round(a.Y - offsetY, 4);
            double x2 = Math.Round(b.X - offsetX, 4);
            double y2 = Math.Round(b.Y - offsetY, 4);
            if (Math.Abs(x1) < 0.00005) x1 = 0.0;
            if (Math.Abs(y1) < 0.00005) y1 = 0.0;
            if (Math.Abs(x2) < 0.00005) x2 = 0.0;
            if (Math.Abs(y2) < 0.00005) y2 = 0.0;
            double dx = x2 - x1;
            double dy = y2 - y1;
            if (dx * dx + dy * dy < 0.000001)
                return;
            list.Add(new DielineSegmentDto(x1, y1, x2, y2, layer));
        }

        private static List<DielinePanelZone> BuildPanelZones(
            DielineSpec spec,
            DielineDesign design,
            DielineNet net,
            double offsetX,
            double offsetY,
            double flatW,
            double flatH)
        {
            List<DielinePanelZone> zones = new List<DielinePanelZone>();
            if (net == null || net.Parts.Count == 0)
            {
                AddZoneClamped(zones, "front", "正面", flatW * 0.1, flatH * 0.1, flatW * 0.8, flatH * 0.8, "front", flatW, flatH);
                return zones;
            }

            double delta = spec.Basis == 1 ? spec.Board : (spec.Basis == 2 ? -spec.Board : 0.0);
            double effL = Math.Max(10.0, spec.L + delta);
            double effW = Math.Max(10.0, spec.W + delta);
            double effH = Math.Max(10.0, spec.H + delta);

            DielinePart p0 = net.Parts[0];
            double fx = p0.Face.X - offsetX;
            double fy = p0.Face.Y - offsetY;
            double fw = p0.Face.Width;
            double fh = p0.Face.Height;
            double bLeft = p0.Bounds.Left - offsetX;
            double bTop = p0.Bounds.Top - offsetY;
            double bRight = p0.Bounds.Right - offsetX;
            double bBottom = p0.Bounds.Bottom - offsetY;

            DielineStyleId fam = design.Family;
            bool isFactoryMailer = design.Id >= 215 && design.Id <= 222;

            if (fam == DielineStyleId.Mailer || fam == DielineStyleId.MailerLock || fam == DielineStyleId.Return)
            {
                if (isFactoryMailer)
                {
                    // FactoryMailer: Bottom = Face(0,0,L,W), BackWall = (0,W,L,H), TopLid(Hero Front) = (0,W+H,L,W), FrontTuckWall = (0,W+H+W,L,H)
                    AddZoneClamped(zones, "front", "主顶盖 · 正面", fx, fy + effW + effH, effL, effW, "front", flatW, flatH);
                    AddZoneClamped(zones, "bottom", "底面", fx, fy, effL, effW, "bottom", flatW, flatH);
                    AddZoneClamped(zones, "back", "后侧壁", fx, fy + effW, effL, effH, "back", flatW, flatH);
                    AddZoneClamped(zones, "top", "前翻盖壁", fx, fy + effW + effH + effW, effL, effH, "flap", flatW, flatH);
                    AddZoneClamped(zones, "left", "左侧壁", fx - effH, fy, effH, effW, "left", flatW, flatH);
                    AddZoneClamped(zones, "right", "右侧壁", fx + effL, fy, effH, effW, "right", flatW, flatH);
                }
                else
                {
                    // Classic Mailer: Lid(Hero Front) sits ABOVE Bottom at y = -H - W
                    AddZoneClamped(zones, "front", "主顶盖 · 正面", fx, fy - effH - effW, effL, effW, "front", flatW, flatH);
                    AddZoneClamped(zones, "bottom", "底面", fx, fy, effL, effW, "bottom", flatW, flatH);
                    AddZoneClamped(zones, "back", "后侧壁", fx, fy - effH, effL, effH, "back", flatW, flatH);
                    AddZoneClamped(zones, "flap", "前翻盖壁", fx, fy - effH - effW - effH, effL, effH, "flap", flatW, flatH);
                    AddZoneClamped(zones, "left", "左侧壁", fx - effH, fy, effH, effW, "left", flatW, flatH);
                    AddZoneClamped(zones, "right", "右侧壁", fx + effL, fy, effH, effW, "right", flatW, flatH);
                }
            }
            else if (fam == DielineStyleId.LidBase && net.Parts.Count >= 2)
            {
                // Parts[0] = Outer Base ("底托"), Parts[1] = Top Lid ("上盖"), Parts[2..N] = Inner Sub-Boxes (e.g. N13 6 sub-boxes)
                DielinePart basePart = net.Parts[0];
                DielinePart lidPart = net.Parts[1];

                double lfx = lidPart.Face.X - offsetX;
                double lfy = lidPart.Face.Y - offsetY;
                double lfw = lidPart.Face.Width;
                double lfh = lidPart.Face.Height;
                double lidWallTop = Math.Max(0.0, lidPart.Face.Top - lidPart.Bounds.Top);
                double lidWallBottom = Math.Max(0.0, lidPart.Bounds.Bottom - lidPart.Face.Bottom);
                double lidWallLeft = Math.Max(0.0, lidPart.Face.Left - lidPart.Bounds.Left);
                double lidWallRight = Math.Max(0.0, lidPart.Bounds.Right - lidPart.Face.Right);
                double fallbackLidH = spec.Lid > 0 ? spec.Lid : effH * 0.6;
                if (lidWallTop < 4.0) lidWallTop = fallbackLidH;
                if (lidWallBottom < 4.0) lidWallBottom = fallbackLidH;
                if (lidWallLeft < 4.0) lidWallLeft = fallbackLidH;
                if (lidWallRight < 4.0) lidWallRight = fallbackLidH;

                // Top Lid main hero face ("lid") + 4 walls ("lid_wall")
                AddZoneClamped(zones, "lid_main", "上盖主面 · 正面", lfx, lfy, lfw, lfh, "lid", flatW, flatH);
                AddZoneClamped(zones, "lid_wall_top", "上盖后侧边", lfx, lfy - lidWallTop, lfw, lidWallTop, "lid_wall", flatW, flatH);
                AddZoneClamped(zones, "lid_wall_bottom", "上盖前侧边", lfx, lfy + lfh, lfw, lidWallBottom, "lid_wall", flatW, flatH);
                AddZoneClamped(zones, "lid_wall_left", "上盖左侧边", lfx - lidWallLeft, lfy, lidWallLeft, lfh, "lid_wall", flatW, flatH);
                AddZoneClamped(zones, "lid_wall_right", "上盖右侧边", lfx + lfw, lfy, lidWallRight, lfh, "lid_wall", flatW, flatH);

                // Outer Base main face ("base") + 4 walls ("base_wall")
                double bWallTop = Math.Max(0.0, basePart.Face.Top - basePart.Bounds.Top);
                double bWallBottom = Math.Max(0.0, basePart.Bounds.Bottom - basePart.Face.Bottom);
                double bWallLeft = Math.Max(0.0, basePart.Face.Left - basePart.Bounds.Left);
                double bWallRight = Math.Max(0.0, basePart.Bounds.Right - basePart.Face.Right);
                if (bWallTop < 4.0) bWallTop = effH;
                if (bWallBottom < 4.0) bWallBottom = effH;
                if (bWallLeft < 4.0) bWallLeft = effH;
                if (bWallRight < 4.0) bWallRight = effH;

                AddZoneClamped(zones, "base_main", "底托主面", fx, fy, fw, fh, "base", flatW, flatH);
                AddZoneClamped(zones, "base_wall_top", "底托上侧壁", fx, fy - bWallTop, fw, bWallTop, "base_wall", flatW, flatH);
                AddZoneClamped(zones, "base_wall_bottom", "底托下侧壁", fx, fy + fh, fw, bWallBottom, "base_wall", flatW, flatH);
                AddZoneClamped(zones, "base_wall_left", "底托左侧壁", fx - bWallLeft, fy, bWallLeft, fh, "base_wall", flatW, flatH);
                AddZoneClamped(zones, "base_wall_right", "底托右侧壁", fx + fw, fy, bWallRight, fh, "base_wall", flatW, flatH);

                // Every inner sub-box (e.g. N13 6 mooncake sub-boxes -> Parts[2..7])
                for (int si = 2; si < net.Parts.Count; si++)
                {
                    DielinePart sub = net.Parts[si];
                    if (sub == null) continue;
                    int num = si - 1;
                    string numStr = num < 10 ? ("0" + num.ToString(CultureInfo.InvariantCulture)) : num.ToString(CultureInfo.InvariantCulture);
                    string keyPrefix = "sub_box_" + num.ToString(CultureInfo.InvariantCulture);

                    Rect subFace = (!sub.Face.IsEmpty && sub.Face.Width >= 4.0 && sub.Face.Height >= 4.0) ? sub.Face : sub.Bounds;
                    double sfx = subFace.X - offsetX;
                    double sfy = subFace.Y - offsetY;
                    double sfw = subFace.Width;
                    double sfh = subFace.Height;

                    AddZoneClamped(zones, keyPrefix, "子盒 " + numStr, sfx, sfy, sfw, sfh, "sub_box", flatW, flatH);

                    double swTop = Math.Max(0.0, subFace.Top - sub.Bounds.Top);
                    double swBottom = Math.Max(0.0, sub.Bounds.Bottom - subFace.Bottom);
                    double swLeft = Math.Max(0.0, subFace.Left - sub.Bounds.Left);
                    double swRight = Math.Max(0.0, sub.Bounds.Right - subFace.Right);

                    if (swTop >= 4.0)
                        AddZoneClamped(zones, keyPrefix + "_top", "子盒 " + numStr + " 上侧壁", sfx, sfy - swTop, sfw, swTop, "sub_wall", flatW, flatH);
                    if (swBottom >= 4.0)
                        AddZoneClamped(zones, keyPrefix + "_bottom", "子盒 " + numStr + " 下侧壁", sfx, sfy + sfh, sfw, swBottom, "sub_wall", flatW, flatH);
                    if (swLeft >= 4.0)
                        AddZoneClamped(zones, keyPrefix + "_left", "子盒 " + numStr + " 左侧壁", sfx - swLeft, sfy, swLeft, sfh, "sub_wall", flatW, flatH);
                    if (swRight >= 4.0)
                        AddZoneClamped(zones, keyPrefix + "_right", "子盒 " + numStr + " 右侧壁", sfx + sfw, sfy, swRight, sfh, "sub_wall", flatW, flatH);
                }
            }
            else if (fam == DielineStyleId.Book && net.Parts.Count >= 4)
            {
                // Book box parts: 底托, 面板, 书脊, 背板, 外包纸 (plus optional 外套 on HX38)
                DielinePart coverPart = net.Parts.FirstOrDefault(p => string.Equals(p.Name, "面板", StringComparison.Ordinal));
                DielinePart spinePart = net.Parts.FirstOrDefault(p => string.Equals(p.Name, "书脊", StringComparison.Ordinal));
                DielinePart backPart = net.Parts.FirstOrDefault(p => string.Equals(p.Name, "背板", StringComparison.Ordinal));
                DielinePart wrapPart = net.Parts.FirstOrDefault(p => string.Equals(p.Name, "外包纸", StringComparison.Ordinal));
                DielinePart sleevePart = net.Parts.FirstOrDefault(p => string.Equals(p.Name, "外套", StringComparison.Ordinal));

                if (coverPart != null)
                    AddZoneClamped(zones, "front", "封面 · 面板", coverPart.Face.X - offsetX, coverPart.Face.Y - offsetY, coverPart.Face.Width, coverPart.Face.Height, "front", flatW, flatH);
                if (spinePart != null)
                    AddZoneClamped(zones, "spine", "书脊", spinePart.Face.X - offsetX, spinePart.Face.Y - offsetY, spinePart.Face.Width, spinePart.Face.Height, "spine", flatW, flatH);
                if (backPart != null)
                    AddZoneClamped(zones, "back", "封底 · 背板", backPart.Face.X - offsetX, backPart.Face.Y - offsetY, backPart.Face.Width, backPart.Face.Height, "back", flatW, flatH);

                // Base tray + 4 walls
                double bWallTop = Math.Max(0.0, p0.Face.Top - p0.Bounds.Top);
                double bWallBottom = Math.Max(0.0, p0.Bounds.Bottom - p0.Face.Bottom);
                double bWallLeft = Math.Max(0.0, p0.Face.Left - p0.Bounds.Left);
                double bWallRight = Math.Max(0.0, p0.Bounds.Right - p0.Face.Right);
                AddZoneClamped(zones, "base_main", "底托", fx, fy, fw, fh, "base", flatW, flatH);
                if (bWallTop >= 4.0)
                    AddZoneClamped(zones, "base_wall_top", "底托上侧壁", fx, fy - bWallTop, fw, bWallTop, "base_wall", flatW, flatH);
                if (bWallBottom >= 4.0)
                    AddZoneClamped(zones, "base_wall_bottom", "底托下侧壁", fx, fy + fh, fw, bWallBottom, "base_wall", flatW, flatH);
                if (bWallLeft >= 4.0)
                    AddZoneClamped(zones, "base_wall_left", "底托左侧壁", fx - bWallLeft, fy, bWallLeft, fh, "base_wall", flatW, flatH);
                if (bWallRight >= 4.0)
                    AddZoneClamped(zones, "base_wall_right", "底托右侧壁", fx + fw, fy, bWallRight, fh, "base_wall", flatW, flatH);

                if (wrapPart != null)
                    AddZoneClamped(zones, "wrap", "外包纸展开", wrapPart.Face.X - offsetX, wrapPart.Face.Y - offsetY, wrapPart.Face.Width, wrapPart.Face.Height, "wrap", flatW, flatH);
                if (sleevePart != null)
                    AddZoneClamped(zones, "sleeve_front", "外套主面", sleevePart.Face.X - offsetX, sleevePart.Face.Y - offsetY, sleevePart.Face.Width, sleevePart.Face.Height, "lid", flatW, flatH);
            }
            else if (fam == DielineStyleId.Drawer && net.Parts.Count >= 2)
            {
                DielinePart sleeve = net.Parts[1];
                double sfx = sleeve.Face.X - offsetX;
                double sfy = sleeve.Face.Y - offsetY;
                double sfw = sleeve.Face.Width;
                double sfh = sleeve.Face.Height;
                double sleeveRight = sleeve.Bounds.Right - offsetX;
                double sleeveSide = Math.Max(8.0, effH + 2.0 * spec.Board + spec.Gap);
                if (sfx + sfw + sleeveSide > sleeveRight + 1.5)
                    sleeveSide = effH;

                AddZoneClamped(zones, "sleeve_front", "外袖套 · 正面", sfx, sfy, sfw, sfh, "front", flatW, flatH);
                if (sfx + sfw + sleeveSide <= sleeveRight + 1.5)
                    AddZoneClamped(zones, "sleeve_side_1", "外袖套 · 右侧面", sfx + sfw, sfy, sleeveSide, sfh, "right", flatW, flatH);
                if (sfx + sfw + sleeveSide + sfw <= sleeveRight + 1.5)
                    AddZoneClamped(zones, "sleeve_back", "外袖套 · 背面", sfx + sfw + sleeveSide, sfy, sfw, sfh, "back", flatW, flatH);
                if (sfx + 2.0 * sfw + 2.0 * sleeveSide <= sleeveRight + 1.5)
                    AddZoneClamped(zones, "sleeve_side_2", "外袖套 · 左侧面", sfx + 2.0 * sfw + sleeveSide, sfy, sleeveSide, sfh, "left", flatW, flatH);

                // Inner drawer tray + walls
                AddZoneClamped(zones, "tray_base", "内抽屉底托", fx, fy, fw, fh, "base", flatW, flatH);
                double tWallTop = Math.Max(0.0, p0.Face.Top - p0.Bounds.Top);
                double tWallBottom = Math.Max(0.0, p0.Bounds.Bottom - p0.Face.Bottom);
                double tWallLeft = Math.Max(0.0, p0.Face.Left - p0.Bounds.Left);
                double tWallRight = Math.Max(0.0, p0.Bounds.Right - p0.Face.Right);
                if (tWallTop >= 4.0)
                    AddZoneClamped(zones, "tray_wall_top", "内抽屉上侧壁", fx, fy - tWallTop, fw, tWallTop, "base_wall", flatW, flatH);
                if (tWallBottom >= 4.0)
                    AddZoneClamped(zones, "tray_wall_bottom", "内抽屉下侧壁", fx, fy + fh, fw, tWallBottom, "base_wall", flatW, flatH);
                if (tWallLeft >= 4.0)
                    AddZoneClamped(zones, "tray_wall_left", "内抽屉左侧壁", fx - tWallLeft, fy, tWallLeft, fh, "base_wall", flatW, flatH);
                if (tWallRight >= 4.0)
                    AddZoneClamped(zones, "tray_wall_right", "内抽屉右侧壁", fx + fw, fy, tWallRight, fh, "base_wall", flatW, flatH);
            }
            else if (fam == DielineStyleId.Tray)
            {
                bool hasMultiParts = net.Parts.Count >= 2;
                AddZoneClamped(zones, hasMultiParts ? "base_main" : "front", "底托主面", fx, fy, fw, fh, hasMultiParts ? "base" : "front", flatW, flatH);
                string wallRole = hasMultiParts ? "base_wall" : "top";
                if (fy - bTop >= effH * 0.65)
                    AddZoneClamped(zones, hasMultiParts ? "base_wall_top" : "top", "上侧壁", fx, fy - effH, fw, effH, hasMultiParts ? "base_wall" : "top", flatW, flatH);
                if (bBottom - (fy + fh) >= effH * 0.65)
                    AddZoneClamped(zones, hasMultiParts ? "base_wall_bottom" : "bottom", "下侧壁", fx, fy + fh, fw, effH, hasMultiParts ? "base_wall" : "bottom", flatW, flatH);
                if (fx - bLeft >= effH * 0.65)
                    AddZoneClamped(zones, hasMultiParts ? "base_wall_left" : "left", "左侧壁", fx - effH, fy, effH, fh, hasMultiParts ? "base_wall" : "left", flatW, flatH);
                if (bRight - (fx + fw) >= effH * 0.65)
                    AddZoneClamped(zones, hasMultiParts ? "base_wall_right" : "right", "右侧壁", fx + fw, fy, effH, fh, hasMultiParts ? "base_wall" : "right", flatW, flatH);
                if (wallRole == null) { }

                // Optional dividers (e.g. N06 隔断盘盒)
                for (int di = 1; di < net.Parts.Count; di++)
                {
                    DielinePart div = net.Parts[di];
                    if (div == null) continue;
                    Rect dr = (!div.Face.IsEmpty && div.Face.Width >= 4.0 && div.Face.Height >= 4.0) ? div.Face : div.Bounds;
                    string dLabel = !string.IsNullOrWhiteSpace(div.Name) ? div.Name : ("隔板 " + di.ToString(CultureInfo.InvariantCulture));
                    AddZoneClamped(zones, "divider_" + di.ToString(CultureInfo.InvariantCulture), dLabel, dr.X - offsetX, dr.Y - offsetY, dr.Width, dr.Height, "divider", flatW, flatH);
                }
            }
            else if (fam == DielineStyleId.Reverse
                || fam == DielineStyleId.Straight
                || fam == DielineStyleId.Lock
                || fam == DielineStyleId.Hanger
                || fam == DielineStyleId.Case
                || fam == DielineStyleId.HalfCase
                || fam == DielineStyleId.Handle
                || fam == DielineStyleId.Sleeve
                || fam == DielineStyleId.Band
                || fam == DielineStyleId.Tissue
                || fam == DielineStyleId.Display)
            {
                // Strip / tubular carton layout: Panel 0 (Front L×H), Panel 1 (Right W×H), Panel 2 (Back L×H), Panel 3 (Left W×H)
                AddZoneClamped(zones, "front", "正面", fx, fy, fw, fh, "front", flatW, flatH);
                if (fx + fw + effW <= bRight + 1.5)
                    AddZoneClamped(zones, "right", "右侧面", fx + fw, fy, effW, fh, "right", flatW, flatH);
                if (fx + fw + effW + fw <= bRight + 1.5)
                    AddZoneClamped(zones, "back", "背面", fx + fw + effW, fy, fw, fh, "back", flatW, flatH);
                if (fx + 2 * fw + 2 * effW <= bRight + 1.5)
                    AddZoneClamped(zones, "left", "左侧面", fx + 2 * fw + effW, fy, effW, fh, "left", flatW, flatH);

                // Top lid above Panel 0 or Panel 2
                if (fam != DielineStyleId.Band && fam != DielineStyleId.Sleeve && fy - bTop >= effW * 0.65)
                {
                    double topX = (spec.TopPanelPos == 1 && fx + fw + effW + fw <= bRight + 1.5)
                        ? (fx + fw + effW)
                        : fx;
                    AddZoneClamped(zones, "top", "顶盖", topX, fy - effW, fw, effW, "top", flatW, flatH);
                }

                // Bottom panel below Panel 0 or Panel 2
                if (fam != DielineStyleId.Band && fam != DielineStyleId.Sleeve && bBottom - (fy + fh) >= effW * 0.55)
                {
                    double botDepth = Math.Min(effW, bBottom - (fy + fh));
                    double botX = (spec.BottomMainPos == 1 && fx + fw + effW + fw <= bRight + 1.5)
                        ? (fx + fw + effW)
                        : fx;
                    AddZoneClamped(zones, "bottom", "底面", botX, fy + fh, fw, botDepth, "bottom", flatW, flatH);
                }
            }
            else
            {
                // Generic / Flat / Bag / Custom fallback: expose primary Face of each part
                for (int pi = 0; pi < net.Parts.Count; pi++)
                {
                    DielinePart pt = net.Parts[pi];
                    string role = pi == 0 ? "front" : (pi == 1 ? "back" : "flap");
                    string key = pi == 0 ? "front" : ("part_" + pi);
                    string lbl = !string.IsNullOrWhiteSpace(pt.Name) ? pt.Name : (pi == 0 ? "主视觉面" : ("分件 " + (pi + 1)));
                    Rect r = (!pt.Face.IsEmpty && pt.Face.Width >= 4.0 && pt.Face.Height >= 4.0) ? pt.Face : pt.Bounds;
                    AddZoneClamped(zones, key, lbl, r.X - offsetX, r.Y - offsetY, r.Width, r.Height, role, flatW, flatH);
                }
            }

            if (zones.Count == 0)
            {
                AddZoneClamped(zones, "front", "主视觉面", flatW * 0.08, flatH * 0.08, flatW * 0.84, flatH * 0.84, "front", flatW, flatH);
            }
            return zones;
        }

        private static void AddZoneClamped(
            List<DielinePanelZone> list,
            string key,
            string label,
            double x,
            double y,
            double w,
            double h,
            string role,
            double flatW,
            double flatH)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(w) || double.IsNaN(h))
                return;
            double left = Math.Max(0.0, Math.Min(flatW, x));
            double top = Math.Max(0.0, Math.Min(flatH, y));
            double right = Math.Max(left, Math.Min(flatW, x + w));
            double bottom = Math.Max(top, Math.Min(flatH, y + h));
            double cw = Math.Round(right - left, 2);
            double ch = Math.Round(bottom - top, 2);
            if (cw < 4.0 || ch < 4.0)
                return;

            list.Add(new DielinePanelZone
            {
                Key = key ?? "",
                Label = label ?? "",
                XMm = Math.Round(left, 2),
                YMm = Math.Round(top, 2),
                WidthMm = cw,
                HeightMm = ch,
                Role = role ?? ""
            });
        }

        private static byte[] RenderBlueprintPngBytes(DielineDesignSnapshot snap, int maxEdgePx)
        {
            if (snap == null || !snap.HasDieline || snap.FlatWidthMm <= 0.1 || snap.FlatHeightMm <= 0.1)
                return null;

            try
            {
                int targetMax = Math.Max(320, Math.Min(2048, maxEdgePx > 0 ? maxEdgePx : 1280));
                const float headerH = 44f;
                const float footerH = 26f;
                const float pad = 42f;

                double aspect = snap.FlatWidthMm / snap.FlatHeightMm;
                int availMaxW = targetMax - (int)(pad * 2);
                int availMaxH = targetMax - (int)(pad * 2 + headerH + footerH);
                double drawW, drawH;
                if (aspect >= 1.0)
                {
                    drawW = availMaxW;
                    drawH = drawW / aspect;
                    if (drawH > availMaxH)
                    {
                        drawH = availMaxH;
                        drawW = drawH * aspect;
                    }
                }
                else
                {
                    drawH = availMaxH;
                    drawW = drawH * aspect;
                    if (drawW > availMaxW)
                    {
                        drawW = availMaxW;
                        drawH = drawW / aspect;
                    }
                }

                int bmpW = Math.Max(360, (int)Math.Ceiling(drawW + pad * 2));
                int bmpH = Math.Max(280, (int)Math.Ceiling(drawH + pad * 2 + headerH + footerH));
                double scale = Math.Min(drawW / snap.FlatWidthMm, drawH / snap.FlatHeightMm);
                float ox = (float)((bmpW - snap.FlatWidthMm * scale) * 0.5);
                float oy = (float)(headerH + pad + (drawH - snap.FlatHeightMm * scale) * 0.5);

                using (Drawing.Bitmap bmp = new Drawing.Bitmap(bmpW, bmpH, DrawingImaging.PixelFormat.Format32bppArgb))
                using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                    g.TextRenderingHint = DrawingText.TextRenderingHint.ClearTypeGridFit;
                    g.Clear(Drawing.Color.White);

                    // Subtle panel zone tint & structural labels so both designers and multimodal AI identify Front/Back/Top/Side
                    if (snap.PanelZones != null && snap.PanelZones.Count > 0)
                    {
                        using (Drawing.SolidBrush frontTint = new Drawing.SolidBrush(Drawing.Color.FromArgb(14, 37, 99, 235)))
                        using (Drawing.SolidBrush sideTint = new Drawing.SolidBrush(Drawing.Color.FromArgb(7, 15, 23, 42)))
                        using (Drawing.SolidBrush lblBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(120, 71, 85, 105)))
                        using (Drawing.StringFormat sf = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center })
                        {
                            for (int i = 0; i < snap.PanelZones.Count; i++)
                            {
                                DielinePanelZone z = snap.PanelZones[i];
                                if (z == null || z.WidthMm <= 0 || z.HeightMm <= 0) continue;
                                float zx = ox + (float)(z.XMm * scale);
                                float zy = oy + (float)(z.YMm * scale);
                                float zw = (float)(z.WidthMm * scale);
                                float zh = (float)(z.HeightMm * scale);
                                bool isHero = string.Equals(z.Role, "front", StringComparison.OrdinalIgnoreCase)
                                    || string.Equals(z.Role, "lid", StringComparison.OrdinalIgnoreCase);
                                g.FillRectangle(isHero ? frontTint : sideTint, zx, zy, zw, zh);

                                if (zw >= 36f && zh >= 20f && !string.IsNullOrWhiteSpace(z.Label))
                                {
                                    float fontSize = Math.Max(8f, Math.Min(12.5f, Math.Min(zw * 0.14f, zh * 0.24f)));
                                    using (Drawing.Font zf = new Drawing.Font("Microsoft YaHei UI", fontSize, isHero ? Drawing.FontStyle.Bold : Drawing.FontStyle.Regular, Drawing.GraphicsUnit.Pixel))
                                    {
                                        string txt = isHero ? (z.Label + " (HERO)") : z.Label;
                                        g.DrawString(txt, zf, lblBrush, new Drawing.RectangleF(zx + 2f, zy + 2f, zw - 4f, zh - 4f), sf);
                                    }
                                }
                            }
                        }
                    }

                    // Draw all 5 CAD layers (Guide/Glue -> Crease -> ReverseCrease -> Perf -> Cut on top)
                    int[] drawOrder = new int[] { 3, 1, 4, 2, 0 };
                    using (Drawing.Pen cutPen = new Drawing.Pen(Drawing.Color.FromArgb(215, 43, 88), 1.85f))
                    using (Drawing.Pen creasePen = new Drawing.Pen(Drawing.Color.FromArgb(20, 106, 199), 1.35f))
                    using (Drawing.Pen perfPen = new Drawing.Pen(Drawing.Color.FromArgb(0, 132, 103), 1.35f))
                    using (Drawing.Pen gluePen = new Drawing.Pen(Drawing.Color.FromArgb(170, 100, 0), 1.2f))
                    using (Drawing.Pen revPen = new Drawing.Pen(Drawing.Color.FromArgb(147, 51, 234), 1.35f))
                    {
                        cutPen.LineJoin = Drawing2D.LineJoin.Round;
                        creasePen.DashPattern = new float[] { 5f, 3.5f };
                        perfPen.DashPattern = new float[] { 2.5f, 2f };
                        gluePen.DashPattern = new float[] { 2f, 3f };
                        revPen.DashPattern = new float[] { 6f, 2.5f, 1.8f, 2.5f };

                        for (int oi = 0; oi < drawOrder.Length; oi++)
                        {
                            int layer = drawOrder[oi];
                            Drawing.Pen pen = layer == 0 ? cutPen
                                : (layer == 1 ? creasePen
                                : (layer == 2 ? perfPen
                                : (layer == 3 ? gluePen : revPen)));

                            for (int i = 0; i < snap.Segments.Count; i++)
                            {
                                DielineSegmentDto seg = snap.Segments[i];
                                if (seg.Layer != layer) continue;
                                float x1 = ox + (float)(seg.X1 * scale);
                                float y1 = oy + (float)(seg.Y1 * scale);
                                float x2 = ox + (float)(seg.X2 * scale);
                                float y2 = oy + (float)(seg.Y2 * scale);
                                g.DrawLine(pen, x1, y1, x2, y2);
                            }
                        }
                    }

                    // Header title & overall dimension callout lines
                    float netPxW = (float)(snap.FlatWidthMm * scale);
                    float netPxH = (float)(snap.FlatHeightMm * scale);
                    using (Drawing.Pen dimPen = new Drawing.Pen(Drawing.Color.FromArgb(148, 163, 184), 1.0f))
                    using (Drawing.SolidBrush titleBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(30, 41, 59)))
                    using (Drawing.SolidBrush dimBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(71, 85, 105)))
                    using (Drawing.Font titleFont = new Drawing.Font("Microsoft YaHei UI", 13f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel))
                    using (Drawing.Font dimFont = new Drawing.Font("Microsoft YaHei UI", 10.5f, Drawing.FontStyle.Regular, Drawing.GraphicsUnit.Pixel))
                    using (Drawing.StringFormat centerSf = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center })
                    {
                        string hdr = snap.BoxCode + " " + snap.BoxName + "  ·  "
                            + DielineNet.FormatMm(snap.LengthMm) + "×" + DielineNet.FormatMm(snap.WidthMm) + "×" + DielineNet.FormatMm(snap.HeightMm) + " mm  ·  "
                            + snap.PaperName + " (" + DielineNet.FormatMm(snap.PaperThicknessMm) + " mm)";
                        g.DrawString(hdr, titleFont, titleBrush, new Drawing.RectangleF(12f, 8f, bmpW - 24f, 26f), centerSf);

                        // Top overall flat width callout
                        float dimY = oy - 16f;
                        g.DrawLine(dimPen, ox, dimY, ox + netPxW, dimY);
                        g.DrawLine(dimPen, ox, dimY - 4f, ox, dimY + 4f);
                        g.DrawLine(dimPen, ox + netPxW, dimY - 4f, ox + netPxW, dimY + 4f);
                        g.DrawString("展开宽 " + DielineNet.FormatMm(snap.FlatWidthMm) + " mm × 高 " + DielineNet.FormatMm(snap.FlatHeightMm) + " mm",
                            dimFont, dimBrush, new Drawing.RectangleF(ox, dimY - 16f, netPxW, 15f), centerSf);

                        // Bottom legend
                        string legend = "红实线 = 刀线 Cut   ·   蓝虚线 = 压痕 Crease   ·   绿虚线 = 易撕 Perf   ·   紫点划线 = 反压线";
                        g.DrawString(legend, dimFont, dimBrush, new Drawing.RectangleF(12f, bmpH - footerH + 2f, bmpW - 24f, footerH - 4f), centerSf);
                    }

                    using (MemoryStream ms = new MemoryStream())
                    {
                        bmp.Save(ms, DrawingImaging.ImageFormat.Png);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public string BuildLiveUiSummary()
        {
            if (_design == null || _spec == null)
                return "包装刀线（未初始化）";

            StringBuilder sb = new StringBuilder();
            string dimText = _design.SupportsHeight
                ? (_spec.SizeText + " mm")
                : (DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm");
            sb.Append("盒型 ").Append(_design.Code).Append(" ").Append(_design.Name);
            sb.Append("（").Append(dimText).Append("，纸厚 ").Append(DielineNet.FormatMm(_spec.Board)).Append(" mm");
            sb.Append("，").Append(DielineSpec.GetBasisDisplayName(_spec.Basis)).Append("）");
            sb.Append("；水口=").Append(_spec.EnableRelief ? ("开(" + DielineNet.FormatMm(_spec.EffectiveReliefGap) + "mm)") : "关");
            sb.Append("，锁槽宽=").Append(DielineNet.FormatMm(_spec.EffectiveSlotWidth)).Append("mm");
            sb.Append("，反压线=").Append(_spec.EnableReverseCrease ? "开" : "关");
            if (_design.IsTubularCarton && _design.SupportsHeight)
            {
                int oMode = DielineSpec.DetectTubularOrientationMode(_spec.L, _spec.W, _spec.H);
                sb.Append("；").Append(_design.IsLockBottomBox ? "锁底面=" : "开口面=")
                    .Append(DielineNet.FormatMm(_spec.L)).Append("×").Append(DielineNet.FormatMm(_spec.W))
                    .Append("mm，盒高=").Append(DielineNet.FormatMm(_spec.H)).Append("mm（")
                    .Append(DielineSpec.GetTubularOrientationLabel(oMode)).Append("）");
            }
            if (_design.IsSnapLockBottom)
            {
                sb.Append("；盖子=").Append(_spec.TopPanelPos == 1 ? "上三" : "上一");
                sb.Append("，底部大片=").Append(_spec.BottomMainPos == 1 ? "下三(第3面大片/第1面插片)" : "下一(第1面大片/第3面插片)");
                sb.Append("，底部双插=").Append(_spec.BottomDoubleLock == 1 ? "是" : (_spec.BottomDoubleLock == 2 ? "否" : "自动"));
                sb.Append("，插脚=").Append(DielineNet.FormatMm(_spec.EffectiveFootW)).Append("×").Append(DielineNet.FormatMm(_spec.EffectiveFootH)).Append("mm");
            }
            else if (_design.Family == DielineStyleId.Mailer || _design.Family == DielineStyleId.MailerLock || _design.Family == DielineStyleId.Return)
            {
                sb.Append("；折边=").Append(DielineNet.FormatMm(_spec.EffectiveFoldFlap));
                sb.Append("，侧耳=").Append(DielineNet.FormatMm(_spec.EffectiveSideEar));
                sb.Append("，盖耳=").Append(DielineNet.FormatMm(_spec.EffectiveLidEar));
                sb.Append("，斜距=").Append(DielineNet.FormatMm(_spec.EffectiveBevel)).Append("mm");
            }
            if (_design.SupportsWindow && _spec.WinW > 0 && _spec.WinH > 0)
            {
                sb.Append("；开窗=").Append(DielineNet.FormatMm(_spec.WinW)).Append("×").Append(DielineNet.FormatMm(_spec.WinH)).Append("mm");
            }
            if (_spec.Board >= 0.5)
            {
                double inL, inW, inH, cL, cW, cH, outL, outW, outH;
                _spec.ComputeDimensionEnvelope(out inL, out inW, out inH, out cL, out cW, out cH, out outL, out outW, out outH);
                sb.Append("；有效内空 ").Append(DielineNet.FormatMm(inL)).Append("×").Append(DielineNet.FormatMm(inW));
                if (_design.SupportsHeight) sb.Append("×").Append(DielineNet.FormatMm(inH));
                sb.Append("mm / 外径 ").Append(DielineNet.FormatMm(outL)).Append("×").Append(DielineNet.FormatMm(outW));
                if (_design.SupportsHeight) sb.Append("×").Append(DielineNet.FormatMm(outH));
                sb.Append("mm");
            }
            if (_net != null)
            {
                sb.Append("；展开 ").Append(DielineNet.FormatMm(_net.Width)).Append("×").Append(DielineNet.FormatMm(_net.Height)).Append("mm");
                sb.Append("，").Append(_net.Parts.Count).Append("件");
                sb.Append("，刀长 ").Append(DielineNet.FormatMm(Math.Round(_net.CutLength, 1))).Append("mm");
                sb.Append("，压痕 ").Append(DielineNet.FormatMm(Math.Round(_net.FoldLength, 1))).Append("mm");
            }
            else if (!string.IsNullOrEmpty(_lastError))
            {
                sb.Append("；参数异常：").Append(_lastError);
            }
            if (_isLibraryOpen)
            {
                sb.Append("；当前正打开盒型库");
                if (!string.IsNullOrWhiteSpace(_librarySearchQuery))
                    sb.Append("（搜索：「").Append(_librarySearchQuery).Append("」）");
                else if (!string.IsNullOrWhiteSpace(_libraryCategory))
                    sb.Append("（分类：").Append(_libraryCategory).Append("）");
            }
            if (_checkReport != null && _checkReport.HasWarnings)
            {
                List<DielineIssue> warns = _checkReport.Issues.Where(i => i.Severity == DielineIssueSeverity.Warning).ToList();
                string codes = string.Join(",", warns.Select(w => w.Code).Take(4).ToArray());
                int fixCnt = _checkReport.GetAutoFixableIssues().Count;
                sb.Append("；").Append(warns.Count).Append("项工艺提醒[").Append(codes).Append("]");
                if (fixCnt > 0) sb.Append("(可自动修复").Append(fixCnt).Append("项)");
            }
            return sb.ToString();
        }

        private void UpdateTitleAndSubtitle()
        {
            if (_design == null || _spec == null)
                return;
            string dim = _design.SupportsHeight
                ? (_spec.SizeText + " mm")
                : (DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm");
            Subtitle = _design.Code + " " + _design.Name + " · " + dim;
        }

        private void RecordRecentExportTask(DielineExportResult result)
        {
            if (HostV2 == null || result == null || _design == null || _spec == null)
                return;
            try
            {
                RecentTaskRecord rec = new RecentTaskRecord();
                rec.TaskId = TaskId;
                rec.PluginKey = "dieline";
                rec.PluginName = "包装刀线";
                rec.IconGeoKey = "IconGeoDieline";
                rec.Title = _design.Code + " " + _design.Name + " (" + _spec.SizeText + " mm)";
                rec.Subtitle = "纸厚 " + DielineNet.FormatMm(_spec.Board) + " mm · " + result.WrittenFiles.Count + " 个文件";
                rec.OutputDir = result.OutputDirectory;
                if (!string.IsNullOrEmpty(result.JsonPath))
                    rec.FilePaths.Add(result.JsonPath);
                rec.Parameters["boxId"] = _design.Id;
                rec.Parameters["box"] = _design.Code;
                rec.Parameters["length"] = _spec.L;
                rec.Parameters["width"] = _spec.W;
                rec.Parameters["height"] = _spec.H;
                rec.Parameters["thickness"] = _spec.Board;
                rec.Parameters["basis"] = _spec.Basis;
                HostV2.RecordRecentTask(rec);
            }
            catch
            {
            }
        }

        internal void NotifyToast(string message, ToastLevel level)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;
            RunOnUi(delegate
            {
                Window owner = Host != null ? Host.OwnerWindow : null;
                if (owner != null)
                {
                    UiFeedback.ShowToast(message, level, 0, null, null, owner);
                }
                else if (HostV2 != null)
                {
                    HostV2.ShowToast(message, level.ToString().ToLowerInvariant());
                }
                else if (Host != null)
                {
                    Host.NotifyStatus(message);
                }
            });
        }

        public override TaskStateSnapshot GetSnapshot()
        {
            TaskStateSnapshot snap = base.GetSnapshot();
            snap.CanExecute = IsValid && !IsBusy;
            snap.MissingFields = new List<string>(_missingFields);
            snap.CustomData = BuildResultData();
            return snap;
        }

        protected override void DisposeManaged()
        {
            if (_view != null)
            {
                DielineView v = _view;
                _view = null;
                RunOnUi(delegate { v.DetachFromSession(); });
            }
        }

        private void RaiseModelChanged()
        {
            Action handler = ModelChanged;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        private void RaiseHighlightChanged()
        {
            Action handler = HighlightChanged;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        private static int ParseTubularOrientationArg(object raw, int fallback)
        {
            if (raw == null) return fallback;
            int iv;
            if (OutputPathGuard.TryConvertInt(raw, out iv) && iv >= 0 && iv <= 2)
                return iv;
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s == "standing" || s == "small" || s == "vertical" || s == "normal" || s == "auto"
                || s.Contains("小面") || s.Contains("小底") || s.Contains("立式") || s.Contains("竖") || s.Contains("常规") || s.Contains("端开"))
                return 0;
            if (s == "landscape" || s == "narrow" || s == "horizontal" || s == "wide"
                || s.Contains("窄面") || s.Contains("窄底") || s.Contains("横式") || s.Contains("横装") || s.Contains("横版"))
                return 1;
            if (s == "flat" || s == "large" || s == "shallow"
                || s.Contains("大面") || s.Contains("扁底") || s.Contains("扁盒") || s.Contains("平装") || s.Contains("宽底"))
                return 2;
            return fallback;
        }

        private static int ParsePanelPosArg(object raw, int fallback, string secondLabel, string secondDigit)
        {
            if (raw == null) return fallback;
            int iv;
            if (OutputPathGuard.TryConvertInt(raw, out iv))
            {
                if (iv == 3) return 1;
                if (iv == 1 || iv == 0) return iv;
            }
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s.Contains(secondLabel) || s == secondDigit || s == "panel3" || s == "back" || s == "second") return 1;
            if (s.Contains("一") || s == "0" || s == "panel1" || s == "front" || s == "first") return 0;
            return fallback;
        }

        private static int ParseTriStateArg(object raw, int fallback)
        {
            if (raw == null) return fallback;
            bool bv;
            if (raw is bool)
            {
                bv = (bool)raw;
                return bv ? 1 : 2;
            }
            int iv;
            if (OutputPathGuard.TryConvertInt(raw, out iv) && iv >= 0 && iv <= 2)
                return iv;
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s == "auto" || s.Contains("自动")) return 0;
            if (s == "true" || s == "yes" || s == "on" || s == "是" || s == "开启") return 1;
            if (s == "false" || s == "no" || s == "off" || s == "否" || s == "关闭") return 2;
            return fallback;
        }

        private void MarkPrefilled(string field)
        {
            if (!string.IsNullOrWhiteSpace(field) && !_prefilledFields.Contains(field))
                _prefilledFields.Add(field);
        }

        private void RunOnUi(Action action)
        {
            if (action == null)
                return;
            Dispatcher d = GetDispatcher();
            if (d == null || d.CheckAccess())
            {
                action();
                return;
            }
            d.Invoke(action);
        }

        private T RunOnUiResult<T>(Func<T> func)
        {
            Dispatcher d = GetDispatcher();
            if (d == null || d.CheckAccess())
                return func();
            return d.Invoke(func);
        }

        private Dispatcher GetDispatcher()
        {
            if (_view != null)
                return _view.Dispatcher;
            if (Host != null && Host.OwnerWindow != null)
                return Host.OwnerWindow.Dispatcher;
            if (Application.Current != null)
                return Application.Current.Dispatcher;
            return null;
        }

        private static string FormatExportDisplayLabel(string fmt)
        {
            string lower = (fmt ?? "").Trim().ToLowerInvariant();
            if (lower == "dxf") return "DXF 刀版 (+ 工单/核尺寸)";
            if (lower == "svg") return "SVG 矢量图 (+ 工单/核尺寸)";
            if (lower == "pdf") return "PDF 专色稿 (+ 工单/核尺寸)";
            if (lower == "workorder" || lower == "工单") return "生产打样工单 (_工单.txt)";
            if (lower == "checksvg" || lower == "核尺寸") return "核尺寸图 (_核尺寸.svg)";
            return "全套（SVG + DXF + PDF 专色 + 核尺寸 + 工单）";
        }

        private static int ParseBasisArg(object raw, int fallback)
        {
            if (raw == null)
                return fallback;
            int iv;
            if (OutputPathGuard.TryConvertInt(raw, out iv) && iv >= 0 && iv <= 2)
                return iv;
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s == "inner" || s == "inside" || s.Contains("内")) return 1;
            if (s == "outer" || s == "outside" || s.Contains("外")) return 2;
            if (s == "center" || s == "centerline" || s.Contains("压线") || s.Contains("中心")) return 0;
            return fallback;
        }

        private static object FindArg(Dictionary<string, object> dict, params string[] keys)
        {
            if (dict == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                object v;
                if (dict.TryGetValue(k, out v))
                    return v;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    if (string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                }
            }
            return null;
        }

        private static string GetArgString(Dictionary<string, object> dict, params string[] keys)
        {
            object v = FindArg(dict, keys);
            if (v == null)
                return null;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static string[] GetArgStringArray(Dictionary<string, object> dict, params string[] keys)
        {
            object v = FindArg(dict, keys);
            if (v == null)
                return new string[0];
            string s = v as string;
            if (s != null)
                return string.IsNullOrWhiteSpace(s) ? new string[0] : new string[] { s.Trim() };
            IEnumerable en = v as IEnumerable;
            if (en != null)
            {
                List<string> list = new List<string>();
                foreach (object item in en)
                {
                    if (item == null) continue;
                    string str = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(str))
                        list.Add(str.Trim());
                }
                return list.ToArray();
            }
            return new string[0];
        }

        private static bool TryGetArgInt(Dictionary<string, object> dict, out int value, params string[] keys)
        {
            value = 0;
            object v = FindArg(dict, keys);
            return v != null && OutputPathGuard.TryConvertInt(v, out value);
        }

        private static bool TryGetArgDouble(Dictionary<string, object> dict, out double value, params string[] keys)
        {
            value = 0;
            object v = FindArg(dict, keys);
            return v != null && OutputPathGuard.TryConvertDouble(v, out value);
        }

        private static bool TryGetArgBool(Dictionary<string, object> dict, out bool value, params string[] keys)
        {
            value = false;
            object v = FindArg(dict, keys);
            return v != null && OutputPathGuard.TryConvertBool(v, out value);
        }
    }
}
