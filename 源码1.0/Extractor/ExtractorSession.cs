using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Toolbox.Core;

namespace Toolbox.Extractor
{
    public enum ExtractorViewMode
    {
        Source = 0,
        Keys = 1,
        Logo = 2
    }

    public enum ExtractorTool
    {
        Pan = 0,
        CropKeys = 1,
        CropLogo = 2,
        RectDelete = 3,
        LassoDelete = 5,
        ClickDelete = 6
    }

    public sealed class ExtractorBatchSettings
    {
        public static readonly int[] AllowedScales = new int[] { 20, 10, 5, 1 };

        public int PageScope { get; set; }
        public int Scale { get; set; }
        public int DefaultInkStyle { get; set; }
        public bool Smooth { get; set; }
        public bool SplitLogo { get; set; }
        public bool Folders { get; set; }
        public bool Positions { get; set; }

        public int ScaleIndex
        {
            get { return ScaleToIndex(Scale); }
            set { Scale = IndexToScale(value); }
        }

        public ExtractorBatchSettings()
        {
            PageScope = 0;
            Scale = 20;
            DefaultInkStyle = 0;
            Smooth = true;
            SplitLogo = true;
            Folders = false;
            Positions = false;
        }

        public static int NormalizeScale(int raw)
        {
            if (raw >= 15) return 20;
            if (raw >= 8) return 10;
            if (raw >= 3) return 5;
            return 1;
        }

        public static int ScaleToIndex(int scale)
        {
            int norm = NormalizeScale(scale);
            if (norm == 20) return 0;
            if (norm == 10) return 1;
            if (norm == 5) return 2;
            return 3;
        }

        public static int IndexToScale(int index)
        {
            if (index < 0) index = 0;
            if (index >= AllowedScales.Length) index = AllowedScales.Length - 1;
            return AllowedScales[index];
        }

        public static ExtractorBatchSettings FromDictionary(Dictionary<string, object> dict)
        {
            ExtractorBatchSettings cfg = new ExtractorBatchSettings();
            if (dict == null)
                return cfg;

            int iv;
            bool bv;
            object raw;
            if (TryFind(dict, "page", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
                cfg.PageScope = Math.Max(0, Math.Min(3, iv));
            if (TryFind(dict, "scale", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
                cfg.Scale = NormalizeScale(iv);
            if (TryFind(dict, "style", out raw) && OutputPathGuard.TryConvertInt(raw, out iv))
                cfg.DefaultInkStyle = Math.Max(0, Math.Min(4, iv));
            if (TryFind(dict, "smooth", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
                cfg.Smooth = bv;
            if (TryFind(dict, "splitLogo", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
                cfg.SplitLogo = bv;
            if (TryFind(dict, "folders", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
                cfg.Folders = bv;
            if (TryFind(dict, "positions", out raw) && OutputPathGuard.TryConvertBool(raw, out bv))
                cfg.Positions = bv;

            return cfg;
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            d["scale"] = NormalizeScale(Scale);
            d["page"] = Math.Max(0, Math.Min(3, PageScope));
            d["style"] = Math.Max(0, Math.Min(4, DefaultInkStyle));
            d["smooth"] = Smooth;
            d["splitLogo"] = SplitLogo;
            d["folders"] = Folders;
            d["positions"] = Positions;
            return d;
        }

        public ExtractorBatchSettings Clone()
        {
            return new ExtractorBatchSettings
            {
                PageScope = PageScope,
                Scale = Scale,
                DefaultInkStyle = DefaultInkStyle,
                Smooth = Smooth,
                SplitLogo = SplitLogo,
                Folders = Folders,
                Positions = Positions
            };
        }

        private static bool TryFind(Dictionary<string, object> dict, string key, out object value)
        {
            if (dict.TryGetValue(key, out value))
                return true;
            foreach (KeyValuePair<string, object> kv in dict)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            value = null;
            return false;
        }
    }

    internal sealed class ExtractorCachedPreview
    {
        public int PageScope;
        public bool Smooth;
        public List<Plan> Plans;
        public int LastPageIndex;
        public ExtractorViewMode LastViewMode;
    }

    internal sealed class ExtractorRegionSnapshot
    {
        public bool Existed;
        public System.Drawing.RectangleF Keys;
        public System.Drawing.RectangleF Logo;
        public Cut[][] Omit;

        public static ExtractorRegionSnapshot Capture(Selection current)
        {
            if (current == null)
            {
                return new ExtractorRegionSnapshot
                {
                    Existed = false,
                    Keys = System.Drawing.RectangleF.Empty,
                    Logo = System.Drawing.RectangleF.Empty,
                    Omit = new Cut[0][]
                };
            }
            Cut[][] omitCopy = new Cut[current.Omit != null ? current.Omit.Length : 0][];
            for (int i = 0; i < omitCopy.Length; i++)
            {
                Cut[] step = current.Omit[i];
                omitCopy[i] = step != null ? (Cut[])step.Clone() : new Cut[0];
            }
            return new ExtractorRegionSnapshot
            {
                Existed = true,
                Keys = current.Keys,
                Logo = current.Logo,
                Omit = omitCopy
            };
        }

        public Selection ToSelection()
        {
            if (!Existed)
                return null;
            Cut[][] omitCopy = new Cut[Omit != null ? Omit.Length : 0][];
            for (int i = 0; i < omitCopy.Length; i++)
            {
                Cut[] step = Omit[i];
                omitCopy[i] = step != null ? (Cut[])step.Clone() : new Cut[0];
            }
            return new Selection
            {
                Keys = Keys,
                Logo = Logo,
                Omit = omitCopy
            };
        }
    }

    /// <summary>
    /// Isolated per-tab session for Extractor (文版提取).
    /// Every tab holds its own queue, selected file, batch parameters, per-file style overrides,
    /// preview cache, edit/region undo stacks, output directory, export progress, and cancellation token.
    /// </summary>
    public sealed class ExtractorSession : ToolTaskSessionBase
    {
        // Concurrency coordination across parallel Extractor tabs (purely data-only, zero UI state).
        private static readonly object ActiveExportSync = new object();
        private static readonly Dictionary<string, string> ActiveExportRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly ObservableCollection<Item> _items = new ObservableCollection<Item>();
        private readonly Dictionary<string, ExtractorCachedPreview> _previewCache = new Dictionary<string, ExtractorCachedPreview>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Stack<ExtractorRegionSnapshot>> _regionHistory = new Dictionary<string, Stack<ExtractorRegionSnapshot>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _missingFields = new List<string>();
        private readonly List<string> _prefilledFields = new List<string>();

        private ExtractorView _view;
        private List<Plan> _plans = new List<Plan>();
        private int _selectedItemIndex = -1;
        private int _pageIndex;
        private int _loadTicket;
        private ExtractorViewMode _viewMode = ExtractorViewMode.Keys;
        private ExtractorTool _activeTool = ExtractorTool.Pan;
        private bool _invertPreview;
        private double _zoom = 1.0;
        private bool _isQueuePanelOpen = true;
        private bool _isParamsPanelOpen = true;
        private bool _isLoadingDocument;
        private string _lastExportStatus = "";
        private string _prefillSummary = "";
        private Batch _activeBatch;
        private CancellationTokenSource _exportCts;

        public ExtractorBatchSettings BatchSettings { get; private set; }

        internal ObservableCollection<Item> Items { get { return _items; } }
        internal List<Plan> Plans
        {
            get { return _plans; }
            set { _plans = value ?? new List<Plan>(); }
        }
        internal Batch ActiveBatch { get { return _activeBatch; } }

        public int ItemCount { get { return _items.Count; } }

        public int SelectedItemIndex
        {
            get { return _selectedItemIndex; }
            internal set { _selectedItemIndex = value; }
        }

        internal Item SelectedItem
        {
            get
            {
                if (_selectedItemIndex >= 0 && _selectedItemIndex < _items.Count)
                    return _items[_selectedItemIndex];
                return null;
            }
        }

        public int PageIndex
        {
            get { return _pageIndex; }
            internal set { _pageIndex = value; }
        }

        public ExtractorViewMode ViewMode
        {
            get { return _viewMode; }
            set { _viewMode = value; }
        }

        public ExtractorTool ActiveTool
        {
            get { return _activeTool; }
            set { _activeTool = value; }
        }

        public bool InvertPreview
        {
            get { return _invertPreview; }
            internal set { _invertPreview = value; }
        }

        public double ZoomLevel
        {
            get { return _zoom; }
            internal set { _zoom = value; }
        }

        public bool IsQueuePanelOpen
        {
            get { return _isQueuePanelOpen; }
            internal set { _isQueuePanelOpen = value; }
        }

        public bool IsParamsPanelOpen
        {
            get { return _isParamsPanelOpen; }
            internal set { _isParamsPanelOpen = value; }
        }

        public bool IsLoadingDocument
        {
            get { return _isLoadingDocument; }
            internal set
            {
                if (_isLoadingDocument != value)
                {
                    _isLoadingDocument = value;
                    RaiseStateChanged();
                }
            }
        }

        public string LastExportStatus
        {
            get { return _lastExportStatus ?? ""; }
            internal set { _lastExportStatus = value ?? ""; }
        }

        public string PrefillSummary
        {
            get { return _prefillSummary ?? ""; }
            internal set { _prefillSummary = value ?? ""; }
        }

        public IList<string> MissingFields { get { return _missingFields; } }
        public IList<string> PrefilledFields { get { return _prefilledFields; } }

        public bool HasBlockingMissingFields
        {
            get { return _missingFields.Count > 0; }
        }

        public override bool IsBusy
        {
            get { return _activeBatch != null; }
        }

        public ExtractorView ExtractorView
        {
            get { return EnsureView(); }
        }

        public override FrameworkElement View
        {
            get { return EnsureView(); }
        }

        internal IPluginHost Host { get { return Context.Host; } }
        internal IPluginHostV2 HostV2 { get { return Context.HostV2; } }
        internal SettingsStore Settings { get { return Context.Settings ?? (Context.Host != null ? Context.Host.GetSettings() as SettingsStore : null); } }
        internal ToolTaskContext TaskContext { get { return Context; } }

        public ExtractorSession(ToolTaskContext context)
            : base(
                context,
                !string.IsNullOrWhiteSpace(context != null ? context.Title : null)
                    ? context.Title
                    : (context != null ? context.MakeTabTitle("文版提取") : "文版提取"),
                HelpTopicIds.Art)
        {
            BatchSettings = ExtractorBatchSettings.FromDictionary(context.DefaultsSnapshot);
            if (string.IsNullOrWhiteSpace(OutputRoot))
            {
                OutputRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出");
            }
            UpdateSubtitle();

            if (context.InitialPrefill != null)
            {
                ApplyPrefill(context.InitialPrefill);
            }
        }

        public ExtractorSession(IPluginHost host, SettingsStore settings, string outputRoot = null, Dictionary<string, object> defaults = null)
            : this(new ToolTaskContext(
                "art",
                host,
                settings,
                outputRoot,
                defaults ?? (settings != null ? settings.GetPluginDefaults("art") : SettingsStore.GetFactoryPluginDefaults("art")),
                null))
        {
        }

        internal ExtractorView EnsureView()
        {
            if (_view == null)
            {
                _view = new ExtractorView(this);
            }
            return _view;
        }

        internal int NextLoadTicket()
        {
            return Interlocked.Increment(ref _loadTicket);
        }

        internal int CurrentLoadTicket
        {
            get { return Volatile.Read(ref _loadTicket); }
        }

        protected override void OnOutputRootChanged(string newRoot)
        {
            LastOutputDir = "";
            if (_view != null)
            {
                RunOnUi(delegate { _view.SyncOutputRootText(); });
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
                if (string.IsNullOrWhiteSpace(p))
                    continue;
                if (Directory.Exists(p))
                    return true;
                string ext = Path.GetExtension(p);
                if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;
            RunOnUi(delegate
            {
                AddFiles(paths);
            });
        }

        public int AddFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return 0;
            if (IsBusy)
                throw new InvalidOperationException("当前文版提取任务正在导出中，无法修改文件队列。");

            int beforeCount = _items.Count;
            foreach (string p in Batch.Expand(paths))
            {
                if (_items.Any(z => string.Equals(z.File, p, StringComparison.OrdinalIgnoreCase)))
                    continue;
                Item item = new Item { File = p, Label = Batch.Model(p) };
                item.Set("待导出");
                _items.Add(item);
            }

            int added = _items.Count - beforeCount;
            if (added > 0)
            {
                ClearMissingField("files");
                _lastExportStatus = "";
                if (_selectedItemIndex < 0 || _selectedItemIndex >= _items.Count)
                    _selectedItemIndex = beforeCount;
                else if (beforeCount == 0)
                    _selectedItemIndex = 0;
                else
                    _selectedItemIndex = beforeCount;
            }

            UpdateSubtitle();
            if (_view != null)
            {
                _view.OnQueueItemsAdded(beforeCount, added);
            }
            RaiseStateChanged();
            return added;
        }

        internal bool RemoveItem(Item item)
        {
            if (item == null || IsBusy)
                return false;
            int idx = _items.IndexOf(item);
            if (idx < 0)
                return false;

            InvalidateItemCache(item.File);
            ClearRegionHistoryForFile(item.File);
            _items.RemoveAt(idx);

            if (_items.Count == 0)
            {
                _selectedItemIndex = -1;
                _plans.Clear();
                _pageIndex = 0;
            }
            else if (_selectedItemIndex >= _items.Count)
            {
                _selectedItemIndex = _items.Count - 1;
            }
            else if (_selectedItemIndex < 0)
            {
                _selectedItemIndex = Math.Min(idx, _items.Count - 1);
            }

            UpdateSubtitle();
            if (_view != null)
            {
                _view.OnQueueItemRemoved(idx);
            }
            RaiseStateChanged();
            return true;
        }

        public void ClearQueue()
        {
            if (IsBusy)
                throw new InvalidOperationException("文版提取正在导出中，请先停止当前任务。");
            NextLoadTicket();
            _items.Clear();
            _plans.Clear();
            _previewCache.Clear();
            _regionHistory.Clear();
            _selectedItemIndex = -1;
            _pageIndex = 0;
            _invertPreview = false;
            _lastExportStatus = "";
            UpdateSubtitle();

            if (_view != null)
            {
                _view.OnQueueCleared();
            }
            RaiseStateChanged();
        }

        public void Configure(
            int? pageScope,
            int? scale,
            int? defaultInkStyle,
            bool? splitLogo,
            bool? smooth,
            bool? folders,
            bool? positions,
            string outputRoot)
        {
            if (IsBusy)
                throw new InvalidOperationException("文版提取正在导出中，无法修改参数。");

            bool needReload = false;
            bool needRender = false;

            if (pageScope.HasValue)
            {
                int p = Math.Max(0, Math.Min(3, pageScope.Value));
                if (BatchSettings.PageScope != p)
                {
                    BatchSettings.PageScope = p;
                    _previewCache.Clear();
                    needReload = true;
                }
            }
            if (scale.HasValue)
            {
                int s = ExtractorBatchSettings.NormalizeScale(scale.Value);
                if (BatchSettings.Scale != s)
                {
                    BatchSettings.Scale = s;
                    needRender = true;
                }
            }
            if (defaultInkStyle.HasValue)
            {
                int k = Math.Max(0, Math.Min(4, defaultInkStyle.Value));
                if (BatchSettings.DefaultInkStyle != k)
                {
                    BatchSettings.DefaultInkStyle = k;
                    _invertPreview = false;
                    needRender = true;
                }
            }
            if (splitLogo.HasValue && BatchSettings.SplitLogo != splitLogo.Value)
            {
                BatchSettings.SplitLogo = splitLogo.Value;
                needRender = true;
            }
            if (smooth.HasValue && BatchSettings.Smooth != smooth.Value)
            {
                BatchSettings.Smooth = smooth.Value;
                _previewCache.Clear();
                needReload = true;
            }
            if (folders.HasValue)
                BatchSettings.Folders = folders.Value;
            if (positions.HasValue)
                BatchSettings.Positions = positions.Value;
            if (!string.IsNullOrWhiteSpace(outputRoot))
            {
                OutputRoot = outputRoot.Trim();
            }

            if (_view != null)
            {
                _view.SyncControlsFromSettings();
                if (needReload && SelectedItem != null)
                    _view.LoadSelectedDocument(0, false, true);
                else if (needRender)
                    _view.RenderCurrentPage();
            }
            RaiseStateChanged();
        }

        public Dictionary<string, object> InspectQueue()
        {
            List<object> list = new List<object>();
            for (int i = 0; i < _items.Count; i++)
            {
                Item item = _items[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["file"] = item.File;
                row["label"] = item.Label;
                row["status"] = item.Status;
                row["summary"] = item.Summary;
                row["style"] = item.Style;
                row["logoStyle"] = item.LogoStyle;
                list.Add(row);
            }

            Dictionary<string, object> d = new Dictionary<string, object>();
            d["taskId"] = TaskId;
            d["slotLabel"] = Context.SlotLabel ?? "";
            d["itemCount"] = _items.Count;
            d["busy"] = IsBusy;
            d["page"] = BatchSettings.PageScope;
            d["scale"] = BatchSettings.Scale;
            d["style"] = BatchSettings.DefaultInkStyle;
            d["splitLogo"] = BatchSettings.SplitLogo;
            d["smooth"] = BatchSettings.Smooth;
            d["folders"] = BatchSettings.Folders;
            d["positions"] = BatchSettings.Positions;
            d["outputRoot"] = OutputRoot;
            d["lastOutputDir"] = LastOutputDir ?? "";
            d["viewMode"] = _viewMode.ToString();
            d["activeTool"] = _activeTool.ToString();
            d["items"] = list;
            return d;
        }

        public Dictionary<string, object> BuildLiveUiSnapshot()
        {
            return RunOnUiFunc(delegate
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["pluginKey"] = "art";
                d["taskId"] = TaskId;
                d["itemCount"] = _items.Count;
                d["selectedIndex"] = _selectedItemIndex;
                Item sel = SelectedItem;
                d["selectedFile"] = sel != null ? sel.Label : "";
                d["selectedFilePath"] = sel != null ? sel.File : "";
                d["pageIndex"] = _pageIndex;
                d["pageCount"] = _plans != null ? _plans.Count : 0;
                string vmKey = _viewMode == ExtractorViewMode.Source ? "source"
                    : (_viewMode == ExtractorViewMode.Logo ? "logo" : "keys");
                string vmLabel = _viewMode == ExtractorViewMode.Source ? "原页"
                    : (_viewMode == ExtractorViewMode.Logo ? "Logo" : "键位图");
                d["viewMode"] = vmLabel;
                d["viewModeKey"] = vmKey;
                d["activeTool"] = _activeTool.ToString();
                d["zoomLevel"] = Math.Round(_zoom, 2);
                d["invertPreview"] = _invertPreview;
                d["scale"] = BatchSettings.Scale;
                d["pageScope"] = BatchSettings.PageScope;
                d["defaultInkStyle"] = BatchSettings.DefaultInkStyle;
                d["styleName"] = InkStyleName(BatchSettings.DefaultInkStyle);
                d["smooth"] = BatchSettings.Smooth;
                d["splitLogo"] = BatchSettings.SplitLogo;
                d["folders"] = BatchSettings.Folders;
                d["positions"] = BatchSettings.Positions;
                d["isBusy"] = IsBusy;
                d["isLoadingDocument"] = _isLoadingDocument;
                d["statusText"] = StatusText ?? "";
                d["outputRoot"] = OutputRoot ?? "";
                d["lastOutputDir"] = LastOutputDir ?? "";
                List<string> fileNames = new List<string>();
                for (int i = 0; i < Math.Min(10, _items.Count); i++)
                    fileNames.Add(_items[i].Label);
                d["queueFiles"] = fileNames;
                return d;
            });
        }

        public override Dictionary<string, object> CaptureAsDefaults()
        {
            return BatchSettings.ToDictionary();
        }

        public override void ApplyDefaults(Dictionary<string, object> defaults)
        {
            if (defaults == null)
                return;
            base.ApplyDefaults(defaults);
            ExtractorBatchSettings next = ExtractorBatchSettings.FromDictionary(defaults);
            Configure(
                next.PageScope,
                next.Scale,
                next.DefaultInkStyle,
                next.SplitLogo,
                next.Smooth,
                next.Folders,
                next.Positions,
                null);
        }

        public SettingsValidationResult SaveCurrentAsPluginDefaults()
        {
            Dictionary<string, object> snapshot = CaptureAsDefaults();
            SettingsValidationResult validation;

            if (HostV2 != null)
            {
                validation = HostV2.SavePluginDefaults("art", snapshot);
            }
            else if (Settings != null)
            {
                Settings.TryUpdatePluginDefaults("art", snapshot, null, out validation, true);
            }
            else
            {
                validation = SettingsStore.ValidateBuiltInPluginDefaults("art", snapshot);
            }

            if (validation != null && validation.IsValid)
            {
                NotifyToast("已设为新建任务默认值（不影响当前其他任务）", ToastLevel.Success);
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
                try { AddFiles(payload.AttachedFiles); }
                catch { }
            }

            if (payload.Parameters != null && payload.Parameters.Count > 0)
            {
                int iv;
                bool bv;
                int? page = TryGetArgInt(payload.Parameters, out iv, "page", "pageScope") ? (int?)Math.Max(0, Math.Min(3, iv)) : null;
                int? scale = TryGetArgInt(payload.Parameters, out iv, "scale") ? (int?)ExtractorBatchSettings.NormalizeScale(iv) : null;
                int? style = TryGetArgInt(payload.Parameters, out iv, "style", "ink") ? (int?)Math.Max(0, Math.Min(4, iv)) : null;
                bool? splitLogo = TryGetArgBool(payload.Parameters, out bv, "splitLogo", "split") ? (bool?)bv : null;
                bool? smooth = TryGetArgBool(payload.Parameters, out bv, "smooth") ? (bool?)bv : null;
                bool? folders = TryGetArgBool(payload.Parameters, out bv, "folders") ? (bool?)bv : null;
                bool? positions = TryGetArgBool(payload.Parameters, out bv, "positions") ? (bool?)bv : null;
                string outRoot = TryGetArgString(payload.Parameters, "outputRoot", "outputDir");

                string[] paramPaths = TryGetArgStrings(payload.Parameters, "paths", "files", "path");
                if (paramPaths.Length > 0)
                {
                    try { AddFiles(paramPaths); }
                    catch { }
                }

                Configure(page, scale, style, splitLogo, smooth, folders, positions, outRoot);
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
                    if (string.IsNullOrWhiteSpace(f))
                        continue;
                    if (string.Equals(f, "files", StringComparison.OrdinalIgnoreCase) && _items.Count > 0)
                        continue;
                    if (!_missingFields.Contains(f))
                        _missingFields.Add(f);
                }
            }

            if (_prefilledFields.Count > 0)
            {
                _prefillSummary = "AI 已预填参数";
            }

            ToolPrefillResult result;
            if (_missingFields.Count > 0)
            {
                string first = _missingFields[0];
                string hint = payload.FieldHints != null && payload.FieldHints.ContainsKey(first)
                    ? payload.FieldHints[first]
                    : "请先添加至少一份 PDF 文版后再导出。";
                result = ToolPrefillResult.NeedsInput(first, _missingFields, hint);
            }
            else
            {
                result = ToolPrefillResult.Ok("文版提取参数已预填。");
            }

            if (_view != null)
            {
                RunOnUi(delegate { _view.ApplyPrefillVisuals(_prefilledFields, _missingFields, result.Message); });
            }

            RaiseStateChanged();
            return result;
        }

        public override AiToolResult ExecuteAiCommand(string toolName, Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(toolName))
                return null;
            string name = toolName.Trim().ToLowerInvariant();
            args = args ?? new Dictionary<string, object>();

            if (name == "art_load_files")
            {
                string[] paths = TryGetArgStrings(args, "paths", "path", "files");
                if (paths.Length == 0)
                    return AiToolResult.Fail("请提供要加载的 PDF 文件或文件夹路径。");
                int added = 0;
                int total = 0;
                RunOnUi(delegate
                {
                    added = AddFiles(paths);
                    total = _items.Count;
                });
                AiToolResult res = AiToolResult.Ok("已加入 " + added + " 份 PDF，当前任务队列共 " + total + " 份文版。");
                res.TargetTaskId = TaskId;
                res.NavigateKey = "art";
                res.NavigateLabel = "打开文版提取";
                res.Data["added"] = added;
                res.Data["total"] = total;
                return res;
            }

            if (name == "art_configure")
            {
                int iv;
                bool bv;
                int? page = TryGetArgInt(args, out iv, "page", "pageScope") ? (int?)Math.Max(0, Math.Min(3, iv)) : null;
                int? scale = TryGetArgInt(args, out iv, "scale") ? (int?)ExtractorBatchSettings.NormalizeScale(iv) : null;
                int? style = TryGetArgInt(args, out iv, "style", "ink") ? (int?)Math.Max(0, Math.Min(4, iv)) : null;
                bool? splitLogo = TryGetArgBool(args, out bv, "splitLogo", "split") ? (bool?)bv : null;
                bool? smooth = TryGetArgBool(args, out bv, "smooth") ? (bool?)bv : null;
                bool? folders = TryGetArgBool(args, out bv, "folders") ? (bool?)bv : null;
                bool? positions = TryGetArgBool(args, out bv, "positions") ? (bool?)bv : null;
                string outputRoot = TryGetArgString(args, "outputRoot", "outputDir");

                Dictionary<string, object> snapshot = null;
                RunOnUi(delegate
                {
                    Configure(page, scale, style, splitLogo, smooth, folders, positions, outputRoot);
                    snapshot = InspectQueue();
                });

                AiToolResult res = AiToolResult.Ok("已更新当前文版提取任务参数。", snapshot);
                res.TargetTaskId = TaskId;
                res.NavigateKey = "art";
                res.NavigateLabel = "打开文版提取";
                return res;
            }

            if (name == "art_inspect_queue")
            {
                Dictionary<string, object> info = RunOnUiFunc(delegate { return InspectQueue(); });
                int count = info.ContainsKey("itemCount") ? Convert.ToInt32(info["itemCount"], CultureInfo.InvariantCulture) : 0;
                int scale = info.ContainsKey("scale") ? Convert.ToInt32(info["scale"], CultureInfo.InvariantCulture) : 20;
                int style = info.ContainsKey("style") ? Convert.ToInt32(info["style"], CultureInfo.InvariantCulture) : 0;
                string msg = count == 0
                    ? "文版提取队列当前为空（" + scale + "× · " + InkStyleName(style) + "）。"
                    : "文版提取队列共 " + count + " 份文版（" + scale + "× · " + InkStyleName(style) + "）。";
                AiToolResult res = AiToolResult.Ok(msg, info);
                res.TargetTaskId = TaskId;
                res.NavigateKey = "art";
                res.NavigateLabel = "打开文版提取";
                return res;
            }

            if (name == "art_clear_queue")
            {
                RunOnUi(delegate { ClearQueue(); });
                AiToolResult res = AiToolResult.Ok("已清空当前任务的文件队列。");
                res.TargetTaskId = TaskId;
                res.NavigateKey = "art";
                return res;
            }

            if (name == "art_stop")
            {
                RunOnUi(delegate { CancelWork(); });
                AiToolResult res = AiToolResult.Ok("已请求停止当前文版提取导出。");
                res.TargetTaskId = TaskId;
                return res;
            }

            if (name == "art_run_export")
            {
                int count = RunOnUiFunc(delegate { return _items.Count; });
                if (count == 0)
                    return AiToolResult.Fail("文版提取队列为空，请先加载 PDF 文件。");

                if (progress != null)
                    progress("正在启动文版批量导出…");

                Dictionary<string, object> summary = AwaitOnUi(delegate { return RunExportAsync(progress, ct, true); }, ct);
                string dest = summary != null && summary.ContainsKey("outputDir") ? Convert.ToString(summary["outputDir"]) : "";
                int errors = summary != null && summary.ContainsKey("errors") ? Convert.ToInt32(summary["errors"], CultureInfo.InvariantCulture) : 0;
                string msg = summary != null && summary.ContainsKey("status") ? Convert.ToString(summary["status"]) : "文版导出已完成。";
                AiToolResult res = errors > 0 ? AiToolResult.Fail(msg) : AiToolResult.Ok(msg, summary);
                res.TargetTaskId = TaskId;
                res.OutputFolder = dest;
                res.NavigateKey = "art";
                res.NavigateLabel = "打开文版提取";
                if (!string.IsNullOrEmpty(dest) && Directory.Exists(dest))
                {
                    try
                    {
                        string[] previews = Directory.GetFiles(dest, "*-预览.png", SearchOption.AllDirectories);
                        for (int i = 0; i < Math.Min(6, previews.Length); i++)
                            res.PreviewPaths.Add(previews[i]);
                    }
                    catch { }
                }
                return res;
            }

            return null;
        }

        public async Task<Dictionary<string, object>> RunExportAsync(Action<string> progress, CancellationToken ct, bool silentDialogs = false)
        {
            if (_activeBatch != null)
                throw new InvalidOperationException("当前文版提取任务正在导出中，请先停止当前任务。");
            if (_items.Count == 0)
                throw new InvalidOperationException("队列为空，请先添加 PDF 文版。");
            if (HasBlockingMissingFields)
                throw new InvalidOperationException("存在未补齐的缺项，请先补齐后再导出。");

            string effectiveRoot = OutputRoot;
            if (string.IsNullOrWhiteSpace(effectiveRoot))
                effectiveRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出");

            try
            {
                effectiveRoot = Path.GetFullPath(effectiveRoot);
                Directory.CreateDirectory(effectiveRoot);
            }
            catch (Exception ex)
            {
                string err = "输出目录不可用：" + ex.Message;
                if (!silentDialogs)
                    NotifyToast(err, ToastLevel.Error);
                throw new InvalidOperationException(err, ex);
            }

            string policy = Settings != null && !string.IsNullOrWhiteSpace(Settings.ConflictPolicy)
                ? Settings.ConflictPolicy
                : SettingsStore.ConflictAutoSuffix;

            bool concurrentSameRoot = RegisterActiveExportRoot(TaskId, effectiveRoot);
            if (concurrentSameRoot && string.Equals(policy, SettingsStore.ConflictOverwrite, StringComparison.OrdinalIgnoreCase))
            {
                // Concurrency overwrite guard: never allow two split-screen jobs to clobber the same folder.
                policy = SettingsStore.ConflictAutoSuffix;
                NotifyToast("检测到并行任务共享输出目录，已自动启用独立后缀目录防覆盖。", ToastLevel.Warning);
            }

            string[] inputs = _items.Select(i => i.File).ToArray();
            Batch batch = new Batch
            {
                Page = BatchSettings.PageScope,
                Scale = BatchSettings.Scale,
                Style = BatchSettings.DefaultInkStyle,
                Folders = BatchSettings.Folders,
                Positions = BatchSettings.Positions,
                Split = BatchSettings.SplitLogo,
                Smooth = BatchSettings.Smooth,
                Root = effectiveRoot,
                TaskId = TaskId,
                ConflictPolicy = policy
            };

            for (int i = 0; i < _items.Count; i++)
            {
                Item item = _items[i];
                batch.Styles[item.File] = item.Style;
                batch.LogoStyles[item.File] = item.LogoStyle;
                batch.Regions[item.File] = CloneRegionsMap(item.Regions);
                item.Set("等待中");
            }

            _activeBatch = batch;
            _exportCts = CancellationTokenSource.CreateLinkedTokenSource(ct, Context.TaskCancellation.Token);
            RunState = TaskRunState.Running;
            Progress = 0.0;
            StatusText = "准备导出…";
            _lastExportStatus = "准备导出…";

            if (_view != null)
            {
                _view.OnExportStarted(_items.Count);
            }
            RaiseStateChanged();

            List<string> failures = new List<string>();
            string finalStatus = "已完成";
            int errors = 0;
            bool stopped = false;

            batch.State = delegate(int idx, string stateText)
            {
                RunOnUi(delegate
                {
                    if (idx >= 0 && idx < _items.Count)
                    {
                        _items[idx].Set(stateText);
                        if (stateText == "正在导出")
                        {
                            string msg = "正在导出 " + (idx + 1) + " / " + _items.Count + "  ·  " + _items[idx].Label;
                            StatusText = msg;
                            _lastExportStatus = msg;
                            Progress = (double)idx / Math.Max(1, _items.Count);
                            if (_view != null) _view.OnExportProgress(idx, _items.Count, msg);
                            if (progress != null) progress(msg);
                        }
                        else
                        {
                            Progress = (double)(idx + 1) / Math.Max(1, _items.Count);
                            if (_view != null) _view.OnExportProgress(idx + 1, _items.Count, _lastExportStatus);
                        }
                    }
                    if (!string.IsNullOrEmpty(batch.Destination))
                        LastOutputDir = batch.Destination;
                });
            };

            batch.Log = delegate(string line, string path)
            {
                RunOnUi(delegate
                {
                    if (string.IsNullOrEmpty(line))
                        return;
                    if (line.StartsWith("失败"))
                        failures.Add(line);
                    if (line.StartsWith("处理完成") || line.StartsWith("已停止") || line.StartsWith("失败"))
                    {
                        finalStatus = line
                            .Replace("处理完成    成功 ", "已导出 ")
                            .Replace("    跳过 ", "  跳过 ")
                            .Replace("    异常 0 份", "");
                        _lastExportStatus = finalStatus;
                        StatusText = finalStatus;
                        if (_view != null) _view.OnExportStatusText(finalStatus, line);
                    }
                });
            };

            using (_exportCts.Token.Register(delegate { batch.Stop = true; }))
            {
                try
                {
                    errors = await Task.Run(delegate { return batch.Run(inputs); });
                    if (!string.IsNullOrEmpty(batch.Destination))
                        LastOutputDir = batch.Destination;
                    stopped = batch.Stop || _exportCts.IsCancellationRequested;
                }
                catch (OperationCanceledException)
                {
                    stopped = true;
                    finalStatus = "已取消导出";
                    _lastExportStatus = finalStatus;
                    StatusText = finalStatus;
                }
                catch (Exception ex)
                {
                    errors = 1;
                    finalStatus = ex.Message;
                    _lastExportStatus = "导出失败";
                    StatusText = "导出失败";
                    if (!silentDialogs)
                    {
                        ShowErrorDialog("导出失败", ex.Message);
                    }
                }
                finally
                {
                    UnregisterActiveExportRoot(TaskId);
                    _activeBatch = null;
                    if (_exportCts != null)
                    {
                        try { _exportCts.Dispose(); } catch { }
                        _exportCts = null;
                    }

                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (_items[i].Status == "等待中")
                            _items[i].Set("待导出");
                    }

                    if (stopped)
                    {
                        RunState = TaskRunState.Cancelled;
                        StatusText = string.IsNullOrEmpty(finalStatus) ? "已停止" : finalStatus;
                    }
                    else if (errors > 0)
                    {
                        RunState = TaskRunState.Error;
                        StatusText = string.IsNullOrEmpty(finalStatus) ? "导出完成（部分需检查）" : finalStatus;
                    }
                    else
                    {
                        RunState = TaskRunState.Completed;
                        Progress = 1.0;
                        StatusText = string.IsNullOrEmpty(finalStatus) ? "导出完成" : finalStatus;
                    }

                    if (_view != null)
                    {
                        _view.OnExportFinished(stopped, errors, finalStatus);
                    }
                    RaiseStateChanged();
                }
            }

            if (!stopped)
            {
                RecordExportRecentTask(inputs, LastOutputDir, finalStatus);
                if (!silentDialogs)
                {
                    if (errors > 0 && failures.Count > 0)
                    {
                        ShowWarningDialog("部分文版需要检查", string.Join("\n", failures));
                    }
                    else if (errors == 0)
                    {
                        NotifyToast("文版导出完成：" + finalStatus, ToastLevel.Success);
                    }
                }
            }
            else if (!silentDialogs)
            {
                NotifyToast("已取消当前文版导出任务。", ToastLevel.Info);
            }

            Dictionary<string, object> res = new Dictionary<string, object>();
            res["taskId"] = TaskId;
            res["outputDir"] = LastOutputDir ?? "";
            res["errors"] = errors;
            res["cancelled"] = stopped;
            res["status"] = finalStatus;
            res["failures"] = failures;
            res["total"] = inputs.Length;
            return res;
        }

        public override void CancelWork()
        {
            Batch b = _activeBatch;
            if (b != null)
                b.Stop = true;
            CancellationTokenSource cts = _exportCts;
            if (cts != null)
            {
                try { if (!cts.IsCancellationRequested) cts.Cancel(); }
                catch { }
            }
            if (_view != null && b != null)
            {
                RunOnUi(delegate { _view.OnExportStopping(); });
            }
            RaiseStateChanged();
        }

        public override TaskStateSnapshot GetSnapshot()
        {
            TaskStateSnapshot snap = base.GetSnapshot();
            snap.CanExecute = !IsBusy && !HasBlockingMissingFields;
            snap.MissingFields = new List<string>(_missingFields);
            snap.CustomData["itemCount"] = _items.Count;
            snap.CustomData["scale"] = BatchSettings.Scale;
            snap.CustomData["page"] = BatchSettings.PageScope;
            snap.CustomData["style"] = BatchSettings.DefaultInkStyle;
            snap.CustomData["viewMode"] = _viewMode.ToString();
            snap.CustomData["activeTool"] = _activeTool.ToString();
            return snap;
        }

        public override void OnActivated()
        {
            if (_view != null)
            {
                RunOnUi(delegate { _view.OnSessionActivated(); });
            }
        }

        public override void OnDeactivated()
        {
            if (_view != null)
            {
                RunOnUi(delegate { _view.EndGesture(); });
            }
        }

        protected override void DisposeManaged()
        {
            NextLoadTicket();
            UnregisterActiveExportRoot(TaskId);
            if (_view != null)
            {
                ExtractorView v = _view;
                _view = null;
                RunOnUi(delegate { v.Detach(); });
            }
            _previewCache.Clear();
            _regionHistory.Clear();
            _plans.Clear();
        }

        // ==================== Per-Item Preview Cache & Region History ====================

        internal bool TryGetCachedPreview(string filePath, out ExtractorCachedPreview entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(filePath))
                return false;
            ExtractorCachedPreview found;
            if (_previewCache.TryGetValue(filePath, out found)
                && found != null
                && found.PageScope == BatchSettings.PageScope
                && found.Smooth == BatchSettings.Smooth
                && found.Plans != null
                && found.Plans.Count > 0)
            {
                entry = found;
                return true;
            }
            return false;
        }

        internal void PutCachedPreview(string filePath, List<Plan> plans, int pageIndex, ExtractorViewMode mode)
        {
            if (string.IsNullOrEmpty(filePath) || plans == null)
                return;
            _previewCache[filePath] = new ExtractorCachedPreview
            {
                PageScope = BatchSettings.PageScope,
                Smooth = BatchSettings.Smooth,
                Plans = plans,
                LastPageIndex = pageIndex,
                LastViewMode = mode
            };
        }

        internal void UpdateCachedPreviewState(string filePath, int pageIndex, ExtractorViewMode mode)
        {
            if (string.IsNullOrEmpty(filePath))
                return;
            ExtractorCachedPreview entry;
            if (_previewCache.TryGetValue(filePath, out entry) && entry != null)
            {
                entry.LastPageIndex = pageIndex;
                entry.LastViewMode = mode;
            }
        }

        internal void InvalidateItemCache(string filePath)
        {
            if (!string.IsNullOrEmpty(filePath))
                _previewCache.Remove(filePath);
        }

        internal void ClearAllPreviewCaches()
        {
            _previewCache.Clear();
        }

        private static string HistoryKey(string filePath, int pageNumber)
        {
            return (filePath ?? "").ToLowerInvariant() + "|" + pageNumber.ToString(CultureInfo.InvariantCulture);
        }

        internal void PushRegionHistory(string filePath, int pageNumber, Selection currentBeforeChange)
        {
            if (string.IsNullOrEmpty(filePath))
                return;
            string key = HistoryKey(filePath, pageNumber);
            Stack<ExtractorRegionSnapshot> stack;
            if (!_regionHistory.TryGetValue(key, out stack))
            {
                stack = new Stack<ExtractorRegionSnapshot>();
                _regionHistory[key] = stack;
            }
            stack.Push(ExtractorRegionSnapshot.Capture(currentBeforeChange));
        }

        internal bool HasRegionHistory(string filePath, int pageNumber)
        {
            if (string.IsNullOrEmpty(filePath))
                return false;
            Stack<ExtractorRegionSnapshot> stack;
            return _regionHistory.TryGetValue(HistoryKey(filePath, pageNumber), out stack) && stack != null && stack.Count > 0;
        }

        internal bool TryPopRegionHistory(string filePath, int pageNumber, out ExtractorRegionSnapshot snapshot)
        {
            snapshot = null;
            if (string.IsNullOrEmpty(filePath))
                return false;
            Stack<ExtractorRegionSnapshot> stack;
            if (_regionHistory.TryGetValue(HistoryKey(filePath, pageNumber), out stack) && stack != null && stack.Count > 0)
            {
                snapshot = stack.Pop();
                return true;
            }
            return false;
        }

        private void ClearRegionHistoryForFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                return;
            string prefix = filePath.ToLowerInvariant() + "|";
            List<string> keys = _regionHistory.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            for (int i = 0; i < keys.Count; i++)
                _regionHistory.Remove(keys[i]);
        }

        internal void ClearMissingField(string field)
        {
            for (int i = _missingFields.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_missingFields[i], field, StringComparison.OrdinalIgnoreCase))
                    _missingFields.RemoveAt(i);
            }
        }

        internal void UpdateSubtitle()
        {
            if (_items.Count == 0)
                Subtitle = "";
            else if (_items.Count == 1)
                Subtitle = _items[0].Label;
            else
                Subtitle = _items.Count + " 份文版";
        }

        internal void NotifyToast(string message, ToastLevel level)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;
            if (HostV2 != null)
            {
                string lvl = level == ToastLevel.Success ? "success"
                    : level == ToastLevel.Warning ? "warning"
                    : level == ToastLevel.Error ? "error" : "info";
                HostV2.ShowToast(message, lvl);
                return;
            }
            Window owner = Host != null ? Host.OwnerWindow : null;
            UiFeedback.ShowToast(message, level, 3200, null, null, owner);
        }

        private void ShowErrorDialog(string title, string message)
        {
            Window owner = Host != null ? Host.OwnerWindow : null;
            RunOnUi(delegate
            {
                UiFeedback.Alert(owner, title, message, ToastLevel.Error, "知道了");
            });
        }

        private void ShowWarningDialog(string title, string message)
        {
            Window owner = Host != null ? Host.OwnerWindow : null;
            RunOnUi(delegate
            {
                UiFeedback.Alert(owner, title, message, ToastLevel.Warning, "知道了");
            });
        }

        private void RecordExportRecentTask(string[] inputs, string outDir, string summary)
        {
            if (HostV2 == null)
                return;
            try
            {
                RecentTaskRecord rec = new RecentTaskRecord
                {
                    TaskId = TaskId,
                    PluginKey = "art",
                    PluginName = "文版提取",
                    IconGeoKey = "IconGeoArt",
                    Title = inputs != null && inputs.Length == 1
                        ? Path.GetFileName(inputs[0])
                        : ("批量提取 " + (inputs != null ? inputs.Length : 0) + " 份 PDF"),
                    Subtitle = BatchSettings.Scale + "× · " + InkStyleName(BatchSettings.DefaultInkStyle) + (string.IsNullOrEmpty(summary) ? "" : (" · " + summary)),
                    OutputDir = outDir ?? OutputRoot,
                    FilePaths = inputs != null ? new List<string>(inputs) : new List<string>(),
                    Parameters = CaptureAsDefaults()
                };
                HostV2.RecordRecentTask(rec);
            }
            catch { }
        }

        private static bool RegisterActiveExportRoot(string taskId, string normalizedRoot)
        {
            lock (ActiveExportSync)
            {
                bool conflict = false;
                foreach (KeyValuePair<string, string> kv in ActiveExportRoots)
                {
                    if (!string.Equals(kv.Key, taskId, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(kv.Value, normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        conflict = true;
                        break;
                    }
                }
                ActiveExportRoots[taskId] = normalizedRoot;
                return conflict;
            }
        }

        private static void UnregisterActiveExportRoot(string taskId)
        {
            lock (ActiveExportSync)
            {
                ActiveExportRoots.Remove(taskId);
            }
        }

        private static Dictionary<int, Selection> CloneRegionsMap(Dictionary<int, Selection> source)
        {
            Dictionary<int, Selection> copy = new Dictionary<int, Selection>();
            if (source == null)
                return copy;
            foreach (KeyValuePair<int, Selection> kv in source)
            {
                if (kv.Value == null)
                    continue;
                Cut[][] omitCopy = new Cut[kv.Value.Omit != null ? kv.Value.Omit.Length : 0][];
                for (int i = 0; i < omitCopy.Length; i++)
                {
                    Cut[] step = kv.Value.Omit[i];
                    omitCopy[i] = step != null ? (Cut[])step.Clone() : new Cut[0];
                }
                copy[kv.Key] = new Selection
                {
                    Keys = kv.Value.Keys,
                    Logo = kv.Value.Logo,
                    Omit = omitCopy
                };
            }
            return copy;
        }

        internal static string InkStyleName(int style)
        {
            string[] names = new string[] { "自动匹配", "黑底白字", "透明底黑字", "透明底白字", "白底黑字" };
            if (style < 0 || style >= names.Length)
                return names[0];
            return names[style];
        }

        private Dispatcher ResolveDispatcher()
        {
            if (_view != null)
                return _view.Dispatcher;
            if (Host != null && Host.OwnerWindow != null)
                return Host.OwnerWindow.Dispatcher;
            if (Application.Current != null)
                return Application.Current.Dispatcher;
            return null;
        }

        private void RunOnUi(Action action)
        {
            if (action == null)
                return;
            Dispatcher d = ResolveDispatcher();
            if (d == null || d.CheckAccess())
            {
                action();
                return;
            }
            if (!d.HasShutdownStarted)
                d.Invoke(action);
        }

        private T RunOnUiFunc<T>(Func<T> func)
        {
            Dispatcher d = ResolveDispatcher();
            if (d == null || d.CheckAccess())
                return func();
            return d.Invoke(func);
        }

        private T AwaitOnUi<T>(Func<Task<T>> startAsync, CancellationToken ct)
        {
            Dispatcher d = ResolveDispatcher();
            if (d == null || d.CheckAccess())
            {
                Task<T> task = startAsync();
                if (!task.IsCompleted && d != null)
                {
                    DispatcherFrame frame = new DispatcherFrame();
                    task.ContinueWith(delegate { frame.Continue = false; });
                    Dispatcher.PushFrame(frame);
                }
                return task.GetAwaiter().GetResult();
            }
            Task<T> remote = d.Invoke(startAsync);
            remote.Wait(ct);
            return remote.GetAwaiter().GetResult();
        }

        private static object FindArg(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                object val;
                if (args.TryGetValue(keys[i], out val))
                    return val;
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                }
            }
            return null;
        }

        private static bool TryGetArgInt(Dictionary<string, object> args, out int value, params string[] keys)
        {
            value = 0;
            object raw = FindArg(args, keys);
            return raw != null && OutputPathGuard.TryConvertInt(raw, out value);
        }

        private static bool TryGetArgBool(Dictionary<string, object> args, out bool value, params string[] keys)
        {
            value = false;
            object raw = FindArg(args, keys);
            return raw != null && OutputPathGuard.TryConvertBool(raw, out value);
        }

        private static string TryGetArgString(Dictionary<string, object> args, params string[] keys)
        {
            object raw = FindArg(args, keys);
            return raw == null ? null : Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        private static string[] TryGetArgStrings(Dictionary<string, object> args, params string[] keys)
        {
            object raw = FindArg(args, keys);
            if (raw == null)
                return new string[0];
            string s = raw as string;
            if (s != null)
                return string.IsNullOrWhiteSpace(s) ? new string[0] : new string[] { s.Trim() };
            IEnumerable list = raw as IEnumerable;
            if (list != null)
            {
                List<string> res = new List<string>();
                foreach (object o in list)
                {
                    if (o == null) continue;
                    string item = Convert.ToString(o, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(item))
                        res.Add(item.Trim());
                }
                return res.ToArray();
            }
            return new string[0];
        }
    }
}
