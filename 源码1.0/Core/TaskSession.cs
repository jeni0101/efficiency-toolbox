using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;

namespace Toolbox.Core
{
    public static class ToolboxIdentity
    {
        public const string ProductName = "提效工具箱";
        public const string EditionLabel = "1.2";
        public const string DisplayTitle = "提效工具箱 1.2";
        public const string VersionString = "1.2.0.0";
        public const string CompanyName = "WangStudio";
        public const string SingleInstanceMutexName = "WangStudio.Toolbox10.Activate";
        public const string SingleInstanceEventName = @"Local\WangStudio.Toolbox10.Activate";
        public const string SettingsDirName = "Toolbox10";
        public const string LegacySettingsDirName70 = "Toolbox70";
        public const string LegacyUserDataDirName7 = "Toolbox7";
        public const string LegacySettingsDirName60Flash = "Toolbox60Flash";
        public const string LegacySettingsDirName50 = "Toolbox50";
        public const string LegacySettingsDirName48 = "Toolbox48";
        public const string SettingsFileName = "settings.json";
        public const string Backup70FileName = "settings.7.0.backup.json";
        public const string Backup60FlashFileName = "settings.6.0-flash.backup.json";
        public const string Backup50FileName = "settings.5.0.backup.json";
        public const string Backup48FileName = "settings.4.8.backup.json";
    }

    public static class HelpTopicIds
    {
        public const string QuickStart = "quickstart";
        public const string Home = "home";
        public const string Art = "art";
        public const string ArtEdit = "art-edit";
        public const string Serial = "serial";
        public const string SerialNextBatch = "serial-next-batch";
        public const string SerialPerBox = "serial-per-box";
        public const string Proof = "proof";
        public const string Dieline = "dieline";
        public const string TabsSplit = "tabs-split";
        public const string SettingsPlugins = "settings-plugins";
        public const string Shortcuts = "shortcuts";
    }

    public enum TaskRunState
    {
        Idle,
        Running,
        Completed,
        Cancelled,
        Error
    }

    public enum PluginSettingKind
    {
        Toggle,
        CheckBox,
        Choice,
        Integer,
        Decimal,
        Text
    }

    public sealed class PluginSettingOption
    {
        public object Value { get; set; }
        public string Label { get; set; }

        public PluginSettingOption()
        {
            Label = "";
        }

        public PluginSettingOption(object value, string label)
        {
            Value = value;
            Label = label ?? "";
        }
    }

    public sealed class PluginSettingSchema
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Group { get; set; }
        public string Description { get; set; }
        public PluginSettingKind Kind { get; set; }
        public object DefaultValue { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }
        public string Unit { get; set; }
        public bool Required { get; set; }
        public bool RequiresManualSave { get; set; }
        public List<PluginSettingOption> Options { get; set; }

        public PluginSettingSchema()
        {
            Key = "";
            Label = "";
            Group = "";
            Description = "";
            Kind = PluginSettingKind.Text;
            Unit = "";
            Required = false;
            RequiresManualSave = true;
            Options = new List<PluginSettingOption>();
        }
    }

    public sealed class PluginHelpTopicRegistration
    {
        public string TopicId { get; set; }
        public string Category { get; set; }
        public string Title { get; set; }
        public string Summary { get; set; }
        public List<string> Steps { get; set; }
        public string ExampleTitle { get; set; }
        public string ExampleContent { get; set; }
        public List<string> RelatedTopicIds { get; set; }

        public PluginHelpTopicRegistration()
        {
            TopicId = "";
            Category = "";
            Title = "";
            Summary = "";
            Steps = new List<string>();
            ExampleTitle = "";
            ExampleContent = "";
            RelatedTopicIds = new List<string>();
        }
    }

    public sealed class SettingsValidationError
    {
        public string Field { get; set; }
        public string Message { get; set; }

        public SettingsValidationError()
        {
            Field = "";
            Message = "";
        }

        public SettingsValidationError(string field, string message)
        {
            Field = field ?? "";
            Message = message ?? "";
        }
    }

    public sealed class SettingsValidationResult
    {
        public List<SettingsValidationError> Errors { get; set; }

        public bool IsValid
        {
            get { return Errors == null || Errors.Count == 0; }
        }

        public string FirstError
        {
            get
            {
                if (Errors == null || Errors.Count == 0)
                    return "";
                return Errors[0].Message ?? "";
            }
        }

        public SettingsValidationResult()
        {
            Errors = new List<SettingsValidationError>();
        }

        public void AddError(string field, string message)
        {
            if (Errors == null)
                Errors = new List<SettingsValidationError>();
            Errors.Add(new SettingsValidationError(field, message));
        }

        public void Merge(SettingsValidationResult other)
        {
            if (other == null || other.Errors == null || other.Errors.Count == 0)
                return;
            if (Errors == null)
                Errors = new List<SettingsValidationError>();
            for (int i = 0; i < other.Errors.Count; i++)
                Errors.Add(other.Errors[i]);
        }

        public static SettingsValidationResult Valid()
        {
            return new SettingsValidationResult();
        }

        public static SettingsValidationResult Fail(string field, string message)
        {
            SettingsValidationResult res = new SettingsValidationResult();
            res.AddError(field, message);
            return res;
        }
    }

    public sealed class ToolPrefillPayload
    {
        public string PluginKey { get; set; }
        public string SourcePrompt { get; set; }
        public Dictionary<string, object> Parameters { get; set; }
        public List<string> PrefilledFields { get; set; }
        public List<string> MissingFields { get; set; }
        public Dictionary<string, string> FieldHints { get; set; }
        public string[] AttachedFiles { get; set; }
        public bool AutoRunWhenValid { get; set; }
        public bool OpenNewTask { get; set; }

        public bool HasMissingFields
        {
            get { return MissingFields != null && MissingFields.Count > 0; }
        }

        public ToolPrefillPayload()
        {
            PluginKey = "";
            SourcePrompt = "";
            Parameters = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            PrefilledFields = new List<string>();
            MissingFields = new List<string>();
            FieldHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AttachedFiles = new string[0];
            AutoRunWhenValid = false;
            OpenNewTask = true;
        }

        public void SetParam(string key, object value, bool markPrefilled)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;
            if (Parameters == null)
                Parameters = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            Parameters[key] = value;
            if (markPrefilled)
            {
                if (PrefilledFields == null)
                    PrefilledFields = new List<string>();
                if (!ContainsIgnoreCase(PrefilledFields, key))
                    PrefilledFields.Add(key);
            }
        }

        public void MarkMissing(string field, string hint)
        {
            if (string.IsNullOrWhiteSpace(field))
                return;
            if (MissingFields == null)
                MissingFields = new List<string>();
            if (!ContainsIgnoreCase(MissingFields, field))
                MissingFields.Add(field);
            if (!string.IsNullOrEmpty(hint))
            {
                if (FieldHints == null)
                    FieldHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                FieldHints[field] = hint;
            }
        }

        public ToolPrefillPayload Clone()
        {
            ToolPrefillPayload copy = new ToolPrefillPayload();
            copy.PluginKey = PluginKey ?? "";
            copy.SourcePrompt = SourcePrompt ?? "";
            copy.Parameters = OutputPathGuard.CloneDictionary(Parameters);
            copy.PrefilledFields = PrefilledFields != null ? new List<string>(PrefilledFields) : new List<string>();
            copy.MissingFields = MissingFields != null ? new List<string>(MissingFields) : new List<string>();
            copy.FieldHints = FieldHints != null
                ? new Dictionary<string, string>(FieldHints, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            copy.AttachedFiles = AttachedFiles != null ? (string[])AttachedFiles.Clone() : new string[0];
            copy.AutoRunWhenValid = AutoRunWhenValid;
            copy.OpenNewTask = OpenNewTask;
            return copy;
        }

        private static bool ContainsIgnoreCase(List<string> list, string target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    public sealed class ToolPrefillResult
    {
        public bool Applied { get; set; }
        public bool CanExecute { get; set; }
        public string FocusedField { get; set; }
        public List<string> MissingFields { get; set; }
        public List<string> ValidationErrors { get; set; }
        public string Message { get; set; }

        public ToolPrefillResult()
        {
            Applied = true;
            CanExecute = true;
            FocusedField = "";
            MissingFields = new List<string>();
            ValidationErrors = new List<string>();
            Message = "";
        }

        public static ToolPrefillResult Ok(string message)
        {
            ToolPrefillResult res = new ToolPrefillResult();
            res.Applied = true;
            res.CanExecute = true;
            res.Message = message ?? "";
            return res;
        }

        public static ToolPrefillResult NeedsInput(string focusedField, IEnumerable<string> missingFields, string message)
        {
            ToolPrefillResult res = new ToolPrefillResult();
            res.Applied = true;
            res.CanExecute = false;
            res.FocusedField = focusedField ?? "";
            if (missingFields != null)
            {
                foreach (string f in missingFields)
                {
                    if (!string.IsNullOrWhiteSpace(f))
                        res.MissingFields.Add(f);
                }
            }
            res.Message = message ?? "请补齐标红缺项后再执行。";
            return res;
        }
    }

    public sealed class TaskStateSnapshot
    {
        public string TaskId { get; set; }
        public string PluginKey { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Summary { get; set; }
        public TaskRunState RunState { get; set; }
        public bool IsBusy { get; set; }
        public double Progress { get; set; }
        public string StatusText { get; set; }
        public string OutputRoot { get; set; }
        public string LastOutputDir { get; set; }
        public bool CanExecute { get; set; }
        public List<string> MissingFields { get; set; }
        public Dictionary<string, object> CustomData { get; set; }

        public TaskStateSnapshot()
        {
            TaskId = "";
            PluginKey = "";
            Title = "";
            Subtitle = "";
            Summary = "";
            RunState = TaskRunState.Idle;
            IsBusy = false;
            Progress = 0;
            StatusText = "";
            OutputRoot = "";
            LastOutputDir = "";
            CanExecute = true;
            MissingFields = new List<string>();
            CustomData = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class RecentTaskRecord
    {
        public string Id { get; set; }
        public string TaskId { get; set; }
        public string PluginKey { get; set; }
        public string PluginName { get; set; }
        public string IconGeoKey { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string OutputDir { get; set; }
        public List<string> FilePaths { get; set; }
        public Dictionary<string, object> Parameters { get; set; }
        public string LastUsedUtc { get; set; }
        public bool IsSample { get; set; }

        public RecentTaskRecord()
        {
            Id = Guid.NewGuid().ToString("N");
            TaskId = "";
            PluginKey = "";
            PluginName = "";
            IconGeoKey = "";
            Title = "";
            Subtitle = "";
            OutputDir = "";
            FilePaths = new List<string>();
            Parameters = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            LastUsedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            IsSample = false;
        }

        public DateTime GetLastUsedLocalTime()
        {
            DateTime parsed;
            if (!string.IsNullOrWhiteSpace(LastUsedUtc)
                && DateTime.TryParse(LastUsedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.ToLocalTime();
            }
            return DateTime.Now;
        }

        public string FormatDisplayTime()
        {
            DateTime local = GetLastUsedLocalTime();
            DateTime today = DateTime.Now.Date;
            if (local.Date == today)
                return local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == today.AddDays(-1))
                return "昨天";
            if (local.Year == today.Year)
                return local.ToString("MM-dd", CultureInfo.InvariantCulture);
            return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public RecentTaskRecord Clone()
        {
            RecentTaskRecord copy = new RecentTaskRecord();
            copy.Id = Id ?? "";
            copy.TaskId = TaskId ?? "";
            copy.PluginKey = PluginKey ?? "";
            copy.PluginName = PluginName ?? "";
            copy.IconGeoKey = IconGeoKey ?? "";
            copy.Title = Title ?? "";
            copy.Subtitle = Subtitle ?? "";
            copy.OutputDir = OutputDir ?? "";
            copy.FilePaths = FilePaths != null ? new List<string>(FilePaths) : new List<string>();
            copy.Parameters = OutputPathGuard.CloneDictionary(Parameters);
            copy.LastUsedUtc = LastUsedUtc ?? DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            copy.IsSample = IsSample;
            return copy;
        }
    }

    public sealed class ToolTaskContext
    {
        public string TaskId { get; private set; }
        public string PluginKey { get; private set; }
        public string Title { get; set; }
        public string SlotLabel { get; set; }
        public string OutputRoot { get; set; }
        public IPluginHost Host { get; private set; }
        public IPluginHostV2 HostV2 { get { return Host as IPluginHostV2; } }
        public SettingsStore Settings { get; private set; }
        public Dictionary<string, object> DefaultsSnapshot { get; set; }
        public ToolPrefillPayload InitialPrefill { get; set; }
        public DateTime CreatedAt { get; private set; }
        public CancellationTokenSource TaskCancellation { get; private set; }

        public ToolTaskContext(
            string pluginKey,
            IPluginHost host,
            SettingsStore settings,
            string outputRoot,
            Dictionary<string, object> defaultsSnapshot,
            ToolPrefillPayload initialPrefill,
            string taskId = null,
            string title = null,
            string slotLabel = null)
        {
            PluginKey = string.IsNullOrWhiteSpace(pluginKey) ? "tool" : pluginKey.Trim();
            TaskId = string.IsNullOrWhiteSpace(taskId)
                ? (PluginKey + "_" + DateTime.UtcNow.ToString("HHmmssfff", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6))
                : taskId.Trim();
            Host = host;
            Settings = settings;
            OutputRoot = !string.IsNullOrWhiteSpace(outputRoot)
                ? outputRoot
                : (host != null && !string.IsNullOrWhiteSpace(host.OutputRoot)
                    ? host.OutputRoot
                    : (settings != null ? settings.GetEffectiveOutputRoot() : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出")));
            Title = title ?? "";
            SlotLabel = slotLabel ?? "";
            DefaultsSnapshot = OutputPathGuard.CloneDictionary(defaultsSnapshot);
            InitialPrefill = initialPrefill != null ? initialPrefill.Clone() : null;
            CreatedAt = DateTime.Now;
            TaskCancellation = new CancellationTokenSource();
        }

        public string MakeTabTitle(string baseName)
        {
            string b = string.IsNullOrWhiteSpace(baseName) ? PluginKey : baseName.Trim();
            if (string.IsNullOrWhiteSpace(SlotLabel))
                return b;
            return b + " · " + SlotLabel.Trim();
        }

        public string GetDefaultString(string key, string fallback)
        {
            object val;
            if (TryFindDefault(key, out val) && val != null)
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            return fallback;
        }

        public int GetDefaultInt(string key, int fallback)
        {
            object val;
            int parsed;
            if (TryFindDefault(key, out val) && OutputPathGuard.TryConvertInt(val, out parsed))
                return parsed;
            return fallback;
        }

        public long GetDefaultLong(string key, long fallback)
        {
            object val;
            long parsed;
            if (TryFindDefault(key, out val) && OutputPathGuard.TryConvertLong(val, out parsed))
                return parsed;
            return fallback;
        }

        public double GetDefaultDouble(string key, double fallback)
        {
            object val;
            double parsed;
            if (TryFindDefault(key, out val) && OutputPathGuard.TryConvertDouble(val, out parsed))
                return parsed;
            return fallback;
        }

        public bool GetDefaultBool(string key, bool fallback)
        {
            object val;
            bool parsed;
            if (TryFindDefault(key, out val) && OutputPathGuard.TryConvertBool(val, out parsed))
                return parsed;
            return fallback;
        }

        private bool TryFindDefault(string key, out object value)
        {
            value = null;
            if (DefaultsSnapshot == null || string.IsNullOrWhiteSpace(key))
                return false;
            if (DefaultsSnapshot.TryGetValue(key, out value))
                return true;
            foreach (KeyValuePair<string, object> kv in DefaultsSnapshot)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            return false;
        }
    }

    public interface IToolTaskSession : IDisposable
    {
        string TaskId { get; }
        string PluginKey { get; }
        string Title { get; }
        string Subtitle { get; }
        string HelpTopicId { get; }
        FrameworkElement View { get; }

        bool IsBusy { get; }
        TaskRunState RunState { get; }
        double Progress { get; }
        string StatusText { get; }
        string OutputRoot { get; set; }
        string LastOutputDir { get; }

        event Action<IToolTaskSession> StateChanged;

        bool CanAcceptFiles(string[] paths);
        void AcceptFiles(string[] paths);
        ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload);
        AiToolResult ExecuteAiCommand(string toolName, Dictionary<string, object> args, Action<string> progress, CancellationToken ct);
        Dictionary<string, object> CaptureAsDefaults();
        void ApplyDefaults(Dictionary<string, object> defaults);
        TaskStateSnapshot GetSnapshot();
        void OnActivated();
        void OnDeactivated();
        void CancelWork();
    }

    public abstract class ToolTaskSessionBase : IToolTaskSession
    {
        private readonly ToolTaskContext _context;
        private bool _disposed;
        private string _title;
        private string _subtitle;
        private string _helpTopicId;
        private string _statusText;
        private string _outputRoot;
        private string _lastOutputDir;
        private TaskRunState _runState;
        private double _progress;

        public event Action<IToolTaskSession> StateChanged;

        protected ToolTaskContext Context { get { return _context; } }
        protected bool IsDisposed { get { return _disposed; } }

        public string TaskId { get { return _context.TaskId; } }
        public string PluginKey { get { return _context.PluginKey; } }

        public virtual string Title
        {
            get { return _title ?? ""; }
            protected set
            {
                string next = value ?? "";
                if (!string.Equals(_title, next, StringComparison.Ordinal))
                {
                    _title = next;
                    RaiseStateChanged();
                }
            }
        }

        public virtual string Subtitle
        {
            get { return _subtitle ?? ""; }
            protected set
            {
                string next = value ?? "";
                if (!string.Equals(_subtitle, next, StringComparison.Ordinal))
                {
                    _subtitle = next;
                    RaiseStateChanged();
                }
            }
        }

        public virtual string HelpTopicId
        {
            get { return string.IsNullOrEmpty(_helpTopicId) ? PluginKey : _helpTopicId; }
            protected set { _helpTopicId = value ?? ""; }
        }

        public abstract FrameworkElement View { get; }

        public virtual bool IsBusy
        {
            get { return _runState == TaskRunState.Running; }
        }

        public virtual TaskRunState RunState
        {
            get { return _runState; }
            protected set
            {
                if (_runState != value)
                {
                    _runState = value;
                    RaiseStateChanged();
                }
            }
        }

        public virtual double Progress
        {
            get { return _progress; }
            protected set
            {
                if (Math.Abs(_progress - value) > 0.0001)
                {
                    _progress = value;
                    RaiseStateChanged();
                }
            }
        }

        public virtual string StatusText
        {
            get { return _statusText ?? ""; }
            protected set
            {
                string next = value ?? "";
                if (!string.Equals(_statusText, next, StringComparison.Ordinal))
                {
                    _statusText = next;
                    RaiseStateChanged();
                }
            }
        }

        public virtual string OutputRoot
        {
            get { return _outputRoot ?? ""; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    return;
                string next = value.Trim();
                if (!string.Equals(_outputRoot, next, StringComparison.OrdinalIgnoreCase))
                {
                    _outputRoot = next;
                    OnOutputRootChanged(next);
                    RaiseStateChanged();
                }
            }
        }

        public virtual string LastOutputDir
        {
            get { return _lastOutputDir ?? ""; }
            protected set
            {
                string next = value ?? "";
                if (!string.Equals(_lastOutputDir, next, StringComparison.OrdinalIgnoreCase))
                {
                    _lastOutputDir = next;
                    RaiseStateChanged();
                }
            }
        }

        protected ToolTaskSessionBase(ToolTaskContext context, string title, string helpTopicId)
        {
            if (context == null)
                throw new ArgumentNullException("context");
            _context = context;
            _title = !string.IsNullOrWhiteSpace(title) ? title : context.Title;
            _subtitle = "";
            _helpTopicId = helpTopicId ?? context.PluginKey;
            _statusText = "就绪";
            _outputRoot = context.OutputRoot ?? "";
            _lastOutputDir = "";
            _runState = TaskRunState.Idle;
            _progress = 0;
        }

        protected virtual void OnOutputRootChanged(string newRoot)
        {
        }

        public virtual bool CanAcceptFiles(string[] paths)
        {
            return false;
        }

        public virtual void AcceptFiles(string[] paths)
        {
        }

        public virtual ToolPrefillResult ApplyPrefill(ToolPrefillPayload payload)
        {
            return ToolPrefillResult.Ok("");
        }

        public virtual AiToolResult ExecuteAiCommand(string toolName, Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            return null;
        }

        public virtual Dictionary<string, object> CaptureAsDefaults()
        {
            return OutputPathGuard.CloneDictionary(_context.DefaultsSnapshot);
        }

        public virtual void ApplyDefaults(Dictionary<string, object> defaults)
        {
            _context.DefaultsSnapshot = OutputPathGuard.CloneDictionary(defaults);
        }

        public virtual TaskStateSnapshot GetSnapshot()
        {
            TaskStateSnapshot snap = new TaskStateSnapshot();
            snap.TaskId = TaskId;
            snap.PluginKey = PluginKey;
            snap.Title = Title;
            snap.Subtitle = Subtitle;
            snap.Summary = string.IsNullOrEmpty(Subtitle) ? Title : (Title + " · " + Subtitle);
            snap.RunState = RunState;
            snap.IsBusy = IsBusy;
            snap.Progress = Progress;
            snap.StatusText = StatusText;
            snap.OutputRoot = OutputRoot;
            snap.LastOutputDir = LastOutputDir;
            snap.CanExecute = !IsBusy;
            return snap;
        }

        public virtual void OnActivated()
        {
        }

        public virtual void OnDeactivated()
        {
        }

        public virtual void CancelWork()
        {
            try
            {
                if (_context.TaskCancellation != null && !_context.TaskCancellation.IsCancellationRequested)
                    _context.TaskCancellation.Cancel();
            }
            catch
            {
            }
        }

        protected void RaiseStateChanged()
        {
            Action<IToolTaskSession> handler = StateChanged;
            if (handler != null)
            {
                try { handler(this); }
                catch { }
            }
        }

        protected virtual void DisposeManaged()
        {
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            try { CancelWork(); } catch { }
            try { DisposeManaged(); } catch { }
            try
            {
                if (_context.TaskCancellation != null)
                    _context.TaskCancellation.Dispose();
            }
            catch
            {
            }
        }
    }

    public sealed class LegacyPluginTaskSession : ToolTaskSessionBase
    {
        private readonly IToolPlugin _plugin;
        private readonly FrameworkElement _view;

        public LegacyPluginTaskSession(IToolPlugin plugin, ToolTaskContext context)
            : base(
                context,
                plugin != null && plugin.Descriptor != null ? plugin.Descriptor.Name : context.PluginKey,
                plugin != null && plugin.Descriptor != null ? plugin.Descriptor.GetEffectiveHelpTopicId() : context.PluginKey)
        {
            if (plugin == null)
                throw new ArgumentNullException("plugin");
            _plugin = plugin;
            _view = plugin.CreateView();
        }

        public IToolPlugin Plugin { get { return _plugin; } }
        public override FrameworkElement View { get { return _view; } }

        public override bool IsBusy
        {
            get
            {
                try { return _plugin.IsBusy; }
                catch { return false; }
            }
        }

        public override string StatusText
        {
            get
            {
                try
                {
                    string badge = _plugin.StatusBadgeText;
                    if (!string.IsNullOrEmpty(badge))
                        return badge;
                }
                catch { }
                return IsBusy ? "运行中" : "就绪";
            }
            protected set { base.StatusText = value; }
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            try { return _plugin.CanAcceptFiles(paths); }
            catch { return false; }
        }

        public override void AcceptFiles(string[] paths)
        {
            _plugin.AcceptFiles(paths);
            RaiseStateChanged();
        }

        public override void CancelWork()
        {
            base.CancelWork();
            try { _plugin.StopCurrentWork(); }
            catch { }
            RaiseStateChanged();
        }
    }

    public static class OutputPathGuard
    {
        private static readonly object _fsLock = new object();

        public static string SanitizeSegment(string name, string fallback)
        {
            string raw = string.IsNullOrWhiteSpace(name) ? (fallback ?? "Output") : name.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
                raw = raw.Replace(invalid[i], '_');
            raw = raw.Trim().TrimEnd('.');
            if (raw.Length == 0)
                raw = string.IsNullOrWhiteSpace(fallback) ? "Output" : fallback;
            return raw;
        }

        public static string ResolveUniqueDirectory(string root, string preferredName, string conflictPolicy)
        {
            if (string.IsNullOrWhiteSpace(root))
                throw new ArgumentException("输出根目录不能为空。", "root");

            string safeName = SanitizeSegment(preferredName, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture));
            string policy = string.IsNullOrWhiteSpace(conflictPolicy) ? SettingsStore.ConflictAutoSuffix : conflictPolicy.Trim();

            lock (_fsLock)
            {
                Directory.CreateDirectory(root);
                string candidate = Path.Combine(root, safeName);

                if (string.Equals(policy, SettingsStore.ConflictOverwrite, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(policy, SettingsStore.ConflictSkip, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(candidate);
                    return candidate;
                }

                if (!Directory.Exists(candidate) && !File.Exists(candidate))
                {
                    Directory.CreateDirectory(candidate);
                    return candidate;
                }

                for (int suffix = 2; suffix < 10000; suffix++)
                {
                    string next = Path.Combine(root, safeName + "_" + suffix.ToString(CultureInfo.InvariantCulture));
                    if (!Directory.Exists(next) && !File.Exists(next))
                    {
                        Directory.CreateDirectory(next);
                        return next;
                    }
                }

                string fallbackDir = Path.Combine(root, safeName + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.CreateDirectory(fallbackDir);
                return fallbackDir;
            }
        }

        public static string ResolveUniqueFilePath(string directory, string fileName, string conflictPolicy)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("目标目录不能为空。", "directory");
            string safeFile = SanitizeSegment(fileName, "output.bin");
            string policy = string.IsNullOrWhiteSpace(conflictPolicy) ? SettingsStore.ConflictAutoSuffix : conflictPolicy.Trim();

            lock (_fsLock)
            {
                Directory.CreateDirectory(directory);
                string candidate = Path.Combine(directory, safeFile);
                if (string.Equals(policy, SettingsStore.ConflictOverwrite, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(policy, SettingsStore.ConflictSkip, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }

                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                    return candidate;

                string stem = Path.GetFileNameWithoutExtension(safeFile);
                string ext = Path.GetExtension(safeFile);
                for (int suffix = 2; suffix < 10000; suffix++)
                {
                    string next = Path.Combine(directory, stem + "_" + suffix.ToString(CultureInfo.InvariantCulture) + ext);
                    if (!File.Exists(next) && !Directory.Exists(next))
                        return next;
                }

                return Path.Combine(directory, stem + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
            }
        }

        public static Dictionary<string, object> CloneDictionary(Dictionary<string, object> src)
        {
            Dictionary<string, object> copy = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (src == null)
                return copy;
            foreach (KeyValuePair<string, object> kv in src)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                    copy[kv.Key] = CloneValue(kv.Value);
            }
            return copy;
        }

        public static object CloneValue(object val)
        {
            if (val == null)
                return null;
            Dictionary<string, object> dict = val as Dictionary<string, object>;
            if (dict != null)
                return CloneDictionary(dict);
            string[] strArr = val as string[];
            if (strArr != null)
                return (string[])strArr.Clone();
            List<string> strList = val as List<string>;
            if (strList != null)
                return new List<string>(strList);
            IList list = val as IList;
            if (list != null)
            {
                List<object> cloned = new List<object>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    cloned.Add(CloneValue(list[i]));
                return cloned;
            }
            return val;
        }

        public static bool TryConvertInt(object val, out int result)
        {
            result = 0;
            if (val == null)
                return false;
            if (val is int) { result = (int)val; return true; }
            if (val is long)
            {
                long l = (long)val;
                if (l < int.MinValue || l > int.MaxValue) return false;
                result = (int)l;
                return true;
            }
            if (val is decimal)
            {
                decimal m = (decimal)val;
                if (m != Math.Truncate(m) || m < int.MinValue || m > int.MaxValue) return false;
                result = (int)m;
                return true;
            }
            if (val is double)
            {
                double d = (double)val;
                if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d - Math.Round(d)) > 1e-9) return false;
                if (d < int.MinValue || d > int.MaxValue) return false;
                result = (int)Math.Round(d);
                return true;
            }
            string s = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(s))
                return false;
            return int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }

        public static bool TryConvertLong(object val, out long result)
        {
            result = 0;
            if (val == null)
                return false;
            if (val is long) { result = (long)val; return true; }
            if (val is int) { result = (int)val; return true; }
            if (val is decimal)
            {
                decimal m = (decimal)val;
                if (m != Math.Truncate(m) || m < long.MinValue || m > long.MaxValue) return false;
                result = (long)m;
                return true;
            }
            if (val is double)
            {
                double d = (double)val;
                if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d - Math.Round(d)) > 1e-9) return false;
                result = (long)Math.Round(d);
                return true;
            }
            string s = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(s))
                return false;
            return long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }

        public static bool TryConvertDouble(object val, out double result)
        {
            result = 0;
            if (val == null)
                return false;
            if (val is double)
            {
                result = (double)val;
                return !double.IsNaN(result) && !double.IsInfinity(result);
            }
            if (val is float)
            {
                result = (float)val;
                return !double.IsNaN(result) && !double.IsInfinity(result);
            }
            if (val is int) { result = (int)val; return true; }
            if (val is long) { result = (long)val; return true; }
            if (val is decimal) { result = (double)(decimal)val; return true; }
            string s = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(s))
                return false;
            return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                && !double.IsNaN(result) && !double.IsInfinity(result);
        }

        public static bool TryConvertBool(object val, out bool result)
        {
            result = false;
            if (val == null)
                return false;
            if (val is bool) { result = (bool)val; return true; }
            if (val is int) { result = (int)val != 0; return true; }
            string s = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(s))
                return false;
            s = s.Trim().ToLowerInvariant();
            if (s == "true" || s == "1" || s == "yes" || s == "on" || s == "是")
            {
                result = true;
                return true;
            }
            if (s == "false" || s == "0" || s == "no" || s == "off" || s == "否")
            {
                result = false;
                return true;
            }
            return false;
        }
    }
}
