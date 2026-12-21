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
using Toolbox.Core;

namespace Toolbox.Dieline
{
    public sealed class DielineSession : ToolTaskSessionBase
    {
        private readonly List<string> _missingFields = new List<string>();
        private readonly List<string> _prefilledFields = new List<string>();
        private readonly DielineUserLibrary _userLibrary;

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
            _activePartIndex = -1;
            _zoom = 1.0;
            _pan = new Vector(0, 0);
            _isDirty = false;
            _missingFields.Clear();
            _prefilledFields.Clear();
            _prefillSummary = "";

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
            string msg = actionVerb + " " + _design.Title + "（" + dimText
                + "，纸厚 " + DielineNet.FormatMm(_spec.Board) + " mm，展开 "
                + DielineNet.FormatMm(_net.Width) + " × " + DielineNet.FormatMm(_net.Height) + " mm）。";

            if (_missingFields.Count > 0)
            {
                msg += " 当前暂按标准尺寸预览，如需调整可补充：" + string.Join("、", _missingFields.ToArray()) + "。";
            }

            AiToolResult ok = AiToolResult.Ok(msg, data);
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
            if (openLib)
            {
                OpenLibrary(query, category, "all");
            }

            List<object> items = new List<object>();
            StringBuilder sb = new StringBuilder();
            int showCount = Math.Min(matches.Count, limit);
            sb.Append("共找到 " + matches.Count + " 款匹配盒型");
            if (!string.IsNullOrEmpty(query))
                sb.Append("（关键词：「" + query + "」）");
            sb.Append(openLib ? "，已在包装刀线盒型库中筛选展示：" : "：");

            for (int i = 0; i < showCount; i++)
            {
                DielineDesign d = matches[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["id"] = d.Id;
                row["code"] = d.Code;
                row["name"] = d.Name;
                row["group"] = d.Group;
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
            data["matches"] = items;

            AiToolResult res = AiToolResult.Ok(sb.ToString(), data);
            res.NavigateKey = "dieline";
            res.NavigateLabel = "打开盒型库";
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
                _activePartIndex = -1;
                switchedBox = true;
                MarkPrefilled("box");
                if (_userLibrary != null)
                {
                    try { _userLibrary.RecordRecentBox(resolvedDesign.Code); }
                    catch { }
                }
            }

            double dv;
            int iv;
            bool bv;

            if (TryGetArgDouble(args, out dv, "length", "l") && dv > 0) { _spec.L = dv; MarkPrefilled("L"); }
            if (TryGetArgDouble(args, out dv, "width", "w") && dv > 0) { _spec.W = dv; MarkPrefilled("W"); }
            if (TryGetArgDouble(args, out dv, "height", "h") && dv > 0) { _spec.H = dv; MarkPrefilled("H"); }

            // Explicit tubular/lock-bottom face orientation switcher ("standing"/"small", "landscape"/"narrow", "flat"/"large")
            object orientObj = FindArg(args, "bottomOrientation", "orientation", "lockBottomOrientation", "锁底面朝向");
            if (orientObj != null && _design != null && _design.IsTubularCarton && _design.SupportsHeight)
            {
                int orientMode = ParseTubularOrientationArg(orientObj, -1);
                if (orientMode >= 0)
                {
                    double nL, nW, nH;
                    DielineSpec.ComputeTubularOrientation(_spec.L, _spec.W, _spec.H, orientMode, out nL, out nW, out nH);
                    _spec.L = nL;
                    _spec.W = nW;
                    _spec.H = nH;
                    MarkPrefilled("L");
                    MarkPrefilled("W");
                    MarkPrefilled("H");
                    MarkPrefilled("BottomMainPos");
                }
            }

            // Guarantee L >= W on boxes that structurally require length >= width (e.g. lock-bottom, carton, bag)
            if (_design != null && _design.RequiresLengthGeWidth && _spec.L < _spec.W)
            {
                double tmp = _spec.L;
                _spec.L = _spec.W;
                _spec.W = tmp;
                MarkPrefilled("L");
                MarkPrefilled("W");
            }

            string material = GetArgString(args, "material", "stock", "paper");
            if (!string.IsNullOrWhiteSpace(material))
            {
                PaperPreset preset;
                if (PaperPreset.TryResolve(material, out preset))
                {
                    _spec.Board = preset.ThicknessMm;
                    MarkPrefilled("Board");
                }
            }
            if (TryGetArgDouble(args, out dv, "thickness", "board") && dv >= 0)
            {
                _spec.Board = dv;
                MarkPrefilled("Board");
            }

            object basisObj = FindArg(args, "basis", "dimensionBasis");
            if (basisObj != null)
            {
                int bVal = ParseBasisArg(basisObj, _spec.Basis);
                _spec.Basis = bVal;
                MarkPrefilled("Basis");
            }

            if (TryGetArgDouble(args, out dv, "glue")) { _spec.Glue = dv; MarkPrefilled("Glue"); }
            if (TryGetArgDouble(args, out dv, "tuck")) { _spec.Tuck = dv; MarkPrefilled("Tuck"); }
            if (TryGetArgDouble(args, out dv, "ear")) { _spec.Ear = dv; MarkPrefilled("Ear"); }
            if (TryGetArgDouble(args, out dv, "radius")) { _spec.Radius = dv; MarkPrefilled("Radius"); }
            if (TryGetArgDouble(args, out dv, "finger")) { _spec.Finger = dv; MarkPrefilled("Finger"); }
            if (TryGetArgDouble(args, out dv, "gap")) { _spec.Gap = dv; MarkPrefilled("Gap"); }
            if (TryGetArgDouble(args, out dv, "lid")) { _spec.Lid = dv; MarkPrefilled("Lid"); }
            if (TryGetArgDouble(args, out dv, "slot")) { _spec.Slot = dv; MarkPrefilled("Slot"); }
            if (TryGetArgDouble(args, out dv, "wrap")) { _spec.Wrap = dv; MarkPrefilled("Wrap"); }
            if (TryGetArgDouble(args, out dv, "hole")) { _spec.Hole = dv; MarkPrefilled("Hole"); }
            if (TryGetArgDouble(args, out dv, "lock")) { _spec.Lock = dv; MarkPrefilled("Lock"); }
            if (TryGetArgInt(args, out iv, "rows") && iv >= 1 && iv <= 20) { _spec.Rows = iv; MarkPrefilled("Rows"); }
            if (TryGetArgInt(args, out iv, "cols") && iv >= 1 && iv <= 20) { _spec.Cols = iv; MarkPrefilled("Cols"); }

            // Production craft controls: water-gap relief, oblong lock slot width, reverse crease
            if (TryGetArgBool(args, out bv, "enableRelief", "relief", "waterGapEnabled"))
            {
                _spec.EnableRelief = bv;
                MarkPrefilled("EnableRelief");
            }
            if (TryGetArgDouble(args, out dv, "reliefGap", "waterGap") && dv >= 0 && dv <= 8.0)
            {
                _spec.ReliefGap = dv;
                if (dv > 0) _spec.EnableRelief = true;
                MarkPrefilled("ReliefGap");
            }
            if (TryGetArgDouble(args, out dv, "slotWidth", "lockSlotWidth") && dv >= 0 && dv <= 12.0)
            {
                _spec.SlotWidth = dv;
                MarkPrefilled("SlotWidth");
            }
            if (TryGetArgBool(args, out bv, "enableReverseCrease", "reverseCrease"))
            {
                _spec.EnableReverseCrease = bv;
                if (bv) _showReverseCreaseLayer = true;
                MarkPrefilled("EnableReverseCrease");
            }

            // SLQMF mailer structural variables
            if (TryGetArgDouble(args, out dv, "foldFlap", "折边") && dv >= 0) { _spec.FoldFlap = dv; MarkPrefilled("FoldFlap"); }
            if (TryGetArgDouble(args, out dv, "tabH", "凸A") && dv >= 0) { _spec.TabH = dv; MarkPrefilled("TabH"); }
            if (TryGetArgDouble(args, out dv, "tabW", "凸B") && dv >= 0) { _spec.TabW = dv; MarkPrefilled("TabW"); }
            if (TryGetArgDouble(args, out dv, "sideEar", "侧耳") && dv >= 0) { _spec.SideEar = dv; MarkPrefilled("SideEar"); }
            if (TryGetArgDouble(args, out dv, "lidEar", "盖耳") && dv >= 0) { _spec.LidEar = dv; MarkPrefilled("LidEar"); }
            if (TryGetArgDouble(args, out dv, "bevel", "斜距") && dv >= 0) { _spec.Bevel = dv; MarkPrefilled("Bevel"); }

            // SLQMF folding carton & snap-lock bottom structural variables
            object topPosObj = FindArg(args, "topPanelPos", "盖子位置");
            if (topPosObj != null)
            {
                _spec.TopPanelPos = ParsePanelPosArg(topPosObj, _spec.TopPanelPos, "上三", "3");
                MarkPrefilled("TopPanelPos");
            }
            bool flipBottom = false;
            TryGetArgBool(args, out flipBottom, "flipBottomLock");
            object botPosObj = FindArg(args, "bottomMainPos", "底部大片位置");
            if (flipBottom)
            {
                _spec.BottomMainPos = (_spec.BottomMainPos == 1) ? 0 : 1;
                MarkPrefilled("BottomMainPos");
            }
            else if (botPosObj != null)
            {
                _spec.BottomMainPos = ParsePanelPosArg(botPosObj, _spec.BottomMainPos, "下三", "3");
                MarkPrefilled("BottomMainPos");
            }
            object dblLockObj = FindArg(args, "bottomDoubleLock", "底部双插");
            if (dblLockObj != null)
            {
                _spec.BottomDoubleLock = ParseTriStateArg(dblLockObj, _spec.BottomDoubleLock);
                MarkPrefilled("BottomDoubleLock");
            }
            if (TryGetArgDouble(args, out dv, "lockSlit", "锁口") && dv >= 0) { _spec.LockSlit = dv; MarkPrefilled("LockSlit"); }
            if (TryGetArgDouble(args, out dv, "footH", "插脚高") && dv >= 0) { _spec.FootH = dv; MarkPrefilled("FootH"); }
            if (TryGetArgDouble(args, out dv, "footW", "插脚宽") && dv >= 0) { _spec.FootW = dv; MarkPrefilled("FootW"); }

            bool hasWinW = TryGetArgDouble(args, out dv, "winW", "windowWidth");
            if (hasWinW) { _spec.WinW = Math.Max(0, dv); MarkPrefilled("WinW"); }
            bool hasWinH = TryGetArgDouble(args, out dv, "winH", "windowHeight");
            if (hasWinH) { _spec.WinH = Math.Max(0, dv); MarkPrefilled("WinH"); }
            if (TryGetArgDouble(args, out dv, "offsetX", "windowOffsetX")) { _spec.OffsetX = dv; MarkPrefilled("OffsetX"); }
            if (TryGetArgDouble(args, out dv, "offsetY", "windowOffsetY")) { _spec.OffsetY = dv; MarkPrefilled("OffsetY"); }

            if (TryGetArgBool(args, out bv, "window", "hasWindow"))
            {
                if (bv && _design.SupportsWindow && _spec.WinW <= 0 && _spec.WinH <= 0)
                {
                    // Enable a clean, guaranteed-valid centered window cutout automatically
                    double maxW = Math.Max(16, Math.Round(_spec.L * 0.52, 1));
                    double maxH = Math.Max(16, Math.Round((_design.SupportsHeight ? _spec.H : _spec.W) * 0.48, 1));
                    _spec.WinW = Math.Min(maxW, Math.Max(16, _spec.L - 24));
                    _spec.WinH = Math.Min(maxH, Math.Max(16, (_design.SupportsHeight ? _spec.H : _spec.W) - 24));
                    MarkPrefilled("WinW");
                    MarkPrefilled("WinH");
                }
                else if (!bv)
                {
                    _spec.WinW = 0;
                    _spec.WinH = 0;
                }
            }

            string custom = GetArgString(args, "custom", "customLines");
            if (custom != null)
            {
                _spec.Custom = custom;
                MarkPrefilled("Custom");
            }

            _isDirty = true;
            RebuildGeometry(true);
            return switchedBox;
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
            data["enableRelief"] = _spec != null ? _spec.EnableRelief : true;
            data["reliefGap"] = _spec != null ? Math.Round(_spec.ReliefGap, 2) : 0.0;
            data["effectiveReliefGap"] = _spec != null ? Math.Round(_spec.EffectiveReliefGap, 2) : 0.0;
            data["slotWidth"] = _spec != null ? Math.Round(_spec.SlotWidth, 2) : 0.0;
            data["effectiveSlotWidth"] = _spec != null ? Math.Round(_spec.EffectiveSlotWidth, 2) : 0.0;
            data["enableReverseCrease"] = _spec != null ? _spec.EnableReverseCrease : false;
            if (_spec != null)
            {
                data["foldFlap"] = Math.Round(_spec.EffectiveFoldFlap, 2);
                data["tabH"] = Math.Round(_spec.EffectiveTabH, 2);
                data["tabW"] = Math.Round(_spec.EffectiveTabW, 2);
                data["sideEar"] = Math.Round(_spec.EffectiveSideEar, 2);
                data["lidEar"] = Math.Round(_spec.EffectiveLidEar, 2);
                data["bevel"] = Math.Round(_spec.EffectiveBevel, 2);
                data["topPanelPos"] = _spec.TopPanelPos;
                data["bottomMainPos"] = _spec.BottomMainPos;
                data["bottomDoubleLock"] = _spec.BottomDoubleLock;
                data["lockSlit"] = Math.Round(_spec.EffectiveLockSlit, 2);
                data["footH"] = Math.Round(_spec.EffectiveFootH, 2);
                data["footW"] = Math.Round(_spec.EffectiveFootW, 2);
                if (_design != null && _design.IsTubularCarton && _design.SupportsHeight)
                {
                    int oMode = DielineSpec.DetectTubularOrientationMode(_spec.L, _spec.W, _spec.H);
                    data["lockBottomFace"] = DielineNet.FormatMm(_spec.L) + " × " + DielineNet.FormatMm(_spec.W) + " mm";
                    data["bottomOrientation"] = oMode == 0 ? "standing" : (oMode == 1 ? "landscape" : "flat");
                    data["bottomOrientationLabel"] = DielineSpec.GetTubularOrientationLabel(oMode);
                }
            }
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
                sb.Append("；").Append(_checkReport.WarningCount).Append("项工艺提醒");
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
