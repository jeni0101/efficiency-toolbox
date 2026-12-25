using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Toolbox.Core;
using Toolbox.Dieline;
using Toolbox.Extractor;

namespace Toolbox.Plugins
{
    public interface IArtBridge
    {
        FrameworkElement GetEditorView();
        bool IsBusy { get; }
        int ItemCount { get; }
        string OutputRoot { get; set; }
        string LastOutputDir { get; }
        void AddFiles(string[] paths);
        void ClearQueue();
        void Configure(
            int? pageScope,
            int? scale,
            int? defaultInkStyle,
            bool? splitLogo,
            bool? smooth,
            bool? folders,
            bool? positions,
            string outputRoot);
        Dictionary<string, object> InspectQueue();
        Task<Dictionary<string, object>> RunExportAsync(Action<string> progress, CancellationToken ct);
        void StopExport();
    }

    public interface ISerialBridge
    {
        FrameworkElement GetView();
        bool IsBusy { get; }
        string OutputRoot { get; set; }
        string LastOutputDir { get; }
        string LastStatus { get; }
        string LastHint { get; }
        SerialTool.Job BuildSpec();
        void ApplySpec(SerialTool.Job spec, bool refresh);
        void LoadDefaults(bool numeric);
        void RefreshPreview(int desiredPage);
        Task<string> ExportAsync(bool silentErrors, Action<int, int> onProgress, CancellationToken ct);
        void Stop();
    }

    public interface IProofBridge
    {
        FrameworkElement GetView();
        bool IsBusy { get; }
        string BeforeFile { get; }
        string AfterFile { get; }
        string OutputRoot { get; set; }
        int CompareMode { get; set; }
        bool AutoAlign { get; set; }
        bool UseOcr { get; set; }
        void SetFiles(string oldFile, string newFile);
        void ViewResult(int pageNumber, string viewMode, int regionIndex);
        Dictionary<string, object> GetLastResultSnapshot();
        Task<Dictionary<string, object>> RunCompareAsync(Action<string> progress, CancellationToken ct);
        void Stop();
    }

    internal static class AdapterArgs
    {
        public static object Find(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                string target = keys[i];
                object val;
                if (args.TryGetValue(target, out val))
                    return val;
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, target, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                }
            }
            return null;
        }

        public static string GetString(Dictionary<string, object> args, params string[] keys)
        {
            object val = Find(args, keys);
            if (val == null)
                return null;
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        public static string[] GetStringArray(Dictionary<string, object> args, params string[] keys)
        {
            object val = Find(args, keys);
            if (val == null)
                return new string[0];

            string s = val as string;
            if (s != null)
            {
                if (string.IsNullOrWhiteSpace(s))
                    return new string[0];
                return new string[] { s.Trim() };
            }

            IEnumerable enumerable = val as IEnumerable;
            if (enumerable != null)
            {
                List<string> list = new List<string>();
                foreach (object item in enumerable)
                {
                    if (item == null)
                        continue;
                    string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(text))
                        list.Add(text.Trim());
                }
                return list.ToArray();
            }

            return new string[0];
        }

        public static bool TryGetInt(Dictionary<string, object> args, out int value, params string[] keys)
        {
            value = 0;
            object val = Find(args, keys);
            if (val == null)
                return false;
            if (val is int)
            {
                value = (int)val;
                return true;
            }
            if (val is long)
            {
                long l = (long)val;
                if (l < int.MinValue || l > int.MaxValue)
                    return false;
                value = (int)l;
                return true;
            }
            if (val is double)
            {
                double d = (double)val;
                if (double.IsNaN(d) || double.IsInfinity(d))
                    return false;
                value = (int)Math.Round(d);
                return true;
            }
            if (val is decimal)
            {
                value = (int)Math.Round((decimal)val);
                return true;
            }
            string text = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text))
                return false;
            double parsed;
            if (double.TryParse(text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
            {
                value = (int)Math.Round(parsed);
                return true;
            }
            return false;
        }

        public static bool TryGetLong(Dictionary<string, object> args, out long value, params string[] keys)
        {
            value = 0;
            object val = Find(args, keys);
            if (val == null)
                return false;
            if (val is long)
            {
                value = (long)val;
                return true;
            }
            if (val is int)
            {
                value = (int)val;
                return true;
            }
            if (val is double)
            {
                double d = (double)val;
                if (double.IsNaN(d) || double.IsInfinity(d))
                    return false;
                value = (long)Math.Round(d);
                return true;
            }
            if (val is decimal)
            {
                value = (long)Math.Round((decimal)val);
                return true;
            }
            string text = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text))
                return false;
            long parsed;
            if (long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                value = parsed;
                return true;
            }
            double parsedD;
            if (double.TryParse(text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out parsedD))
            {
                value = (long)Math.Round(parsedD);
                return true;
            }
            return false;
        }

        public static bool TryGetDouble(Dictionary<string, object> args, out double value, params string[] keys)
        {
            value = 0;
            object val = Find(args, keys);
            if (val == null)
                return false;
            if (val is double)
            {
                value = (double)val;
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            if (val is float)
            {
                value = (float)val;
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            if (val is int)
            {
                value = (int)val;
                return true;
            }
            if (val is long)
            {
                value = (long)val;
                return true;
            }
            if (val is decimal)
            {
                value = (double)(decimal)val;
                return true;
            }
            string text = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text))
                return false;
            return double.TryParse(text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static bool TryGetMmDouble(Dictionary<string, object> args, out double value, params string[] keys)
        {
            if (TryGetDouble(args, out value, keys))
                return true;
            string raw = GetString(args, keys);
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            string s = raw.Trim().ToLowerInvariant();
            double mult = 1.0;
            if (s.EndsWith("mm"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("毫米"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("cm"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
                mult = 10.0;
            }
            else if (s.EndsWith("厘米") || s.EndsWith("公分"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
                mult = 10.0;
            }
            else if (s.EndsWith("inch"))
            {
                s = s.Substring(0, s.Length - 4).Trim();
                mult = 25.4;
            }
            else if (s.EndsWith("英寸"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
                mult = 25.4;
            }
            else if (s.EndsWith("in"))
            {
                s = s.Substring(0, s.Length - 2).Trim();
                mult = 25.4;
            }
            double parsed;
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed))
            {
                value = Math.Round(parsed * mult, 2);
                return true;
            }
            return false;
        }

        public static bool TryGetBool(Dictionary<string, object> args, out bool value, params string[] keys)
        {
            value = false;
            object val = Find(args, keys);
            if (val == null)
                return false;
            if (val is bool)
            {
                value = (bool)val;
                return true;
            }
            if (val is int)
            {
                value = (int)val != 0;
                return true;
            }
            string text = Convert.ToString(val, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text))
                return false;
            text = text.Trim().ToLowerInvariant();
            if (text == "true" || text == "1" || text == "yes" || text == "on" || text == "是" || text == "开启" || text == "启用")
            {
                value = true;
                return true;
            }
            if (text == "false" || text == "0" || text == "no" || text == "off" || text == "否" || text == "关闭" || text == "禁用")
            {
                value = false;
                return true;
            }
            return false;
        }

        public static Dispatcher GetDispatcher(IPluginHost host)
        {
            if (host != null && host.OwnerWindow != null)
                return host.OwnerWindow.Dispatcher;
            if (Application.Current != null)
                return Application.Current.Dispatcher;
            return null;
        }

        public static T RunOnUi<T>(IPluginHost host, Func<T> func)
        {
            Dispatcher d = GetDispatcher(host);
            if (d == null || d.CheckAccess())
                return func();
            return d.Invoke(func);
        }

        public static void RunOnUi(IPluginHost host, Action action)
        {
            Dispatcher d = GetDispatcher(host);
            if (d == null || d.CheckAccess())
            {
                action();
                return;
            }
            d.Invoke(action);
        }

        public static T AwaitOnHost<T>(IPluginHost host, Func<Task<T>> startAsync, CancellationToken ct)
        {
            Dispatcher d = GetDispatcher(host);
            if (d == null || d.CheckAccess())
            {
                Task<T> task = startAsync();
                if (!task.IsCompleted && d != null)
                {
                    DispatcherFrame frame = new DispatcherFrame();
                    task.ContinueWith(delegate { frame.Continue = false; });
                    Dispatcher.PushFrame(frame);
                }
                return UnwrapTaskResult(task);
            }

            Task<T> remote = d.Invoke(startAsync);
            remote.Wait(ct);
            return UnwrapTaskResult(remote);
        }

        private static T UnwrapTaskResult<T>(Task<T> task)
        {
            try
            {
                return task.GetAwaiter().GetResult();
            }
            catch (AggregateException aex)
            {
                if (aex.InnerExceptions.Count > 0)
                    throw aex.InnerExceptions[0];
                throw;
            }
        }

        public static int MapArtScale(int raw)
        {
            if (raw >= 15) return 20;
            if (raw >= 8) return 10;
            if (raw >= 3) return 5;
            return 1;
        }

        public static string ArtStyleName(int style)
        {
            string[] names = new string[] { "自动匹配文版", "黑底白字", "透明底黑字", "透明底白字", "白底黑字" };
            if (style < 0 || style >= names.Length)
                return "自动匹配文版";
            return names[style];
        }

        public static string ProofModeName(int mode)
        {
            if (mode == 1) return "精细校验";
            if (mode == 2) return "原始像素";
            return "标准校验";
        }

        public static int ParseProofMode(string mode, int fallback)
        {
            if (string.IsNullOrWhiteSpace(mode))
                return fallback;
            string m = mode.Trim().ToLowerInvariant();
            if (m == "fine" || m == "strict" || m == "精细" || m == "严格" || m == "1")
                return 1;
            if (m == "raw" || m == "pixel" || m == "原始" || m == "原像素" || m == "2")
                return 2;
            if (m == "standard" || m == "std" || m == "标准" || m == "0")
                return 0;
            return fallback;
        }

        public static int ParseSerialFormat(object raw, int fallback)
        {
            if (raw == null)
                return fallback;
            if (raw is int || raw is long || raw is double || raw is decimal)
            {
                int idx = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                if (idx >= 0 && idx < SerialTool.Job.Names.Length)
                    return idx;
                return fallback;
            }
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
            int n;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
            {
                if (n >= 0 && n < SerialTool.Job.Names.Length)
                    return n;
            }
            string u = s.ToUpperInvariant().Replace(" ", "").Replace("-", "");
            if (u == "CODE128" || u == "C128" || u == "128") return 0;
            if (u == "CODE39" || u == "C39" || u == "39") return 1;
            if (u == "CODE93" || u == "C93" || u == "93") return 2;
            if (u == "ITF" || u == "I25" || u == "INTERLEAVED2OF5") return 3;
            if (u == "EAN13") return 4;
            if (u == "EAN8") return 5;
            if (u == "UPCA") return 6;
            return fallback;
        }

        public static int ParseCutMode(object raw, int fallback)
        {
            if (raw == null)
                return fallback;
            if (raw is int || raw is long || raw is double || raw is decimal)
            {
                int idx = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                if (idx >= 0 && idx <= 2)
                    return idx;
                return fallback;
            }
            string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s == "0" || s == "none" || s == "无" || s == "无刀线" || s == "print") return 0;
            if (s == "1" || s == "single" || s == "individual" || s == "单码" || s == "单张") return 1;
            if (s == "2" || s == "board" || s == "sheet" || s == "group" || s == "整版" || s == "整版刀线") return 2;
            return fallback;
        }

        public static string SerialCutName(int cut)
        {
            if (cut == 1) return "单码独立刀线";
            if (cut == 2) return "整版外框刀线";
            return "无刀线（仅印刷稿）";
        }
    }

    sealed class DelegateAiTool : IAiTool
    {
        private readonly string _name;
        private readonly string _description;
        private readonly string _schema;
        private readonly AiToolSafety _safety;
        private readonly string _pluginKey;
        private readonly Func<Dictionary<string, object>, AiConfirmationSpec> _confirm;
        private readonly Func<Dictionary<string, object>, Action<string>, CancellationToken, AiToolResult> _execute;

        public DelegateAiTool(
            string name,
            string description,
            string schema,
            AiToolSafety safety,
            string pluginKey,
            Func<Dictionary<string, object>, AiConfirmationSpec> confirm,
            Func<Dictionary<string, object>, Action<string>, CancellationToken, AiToolResult> execute)
        {
            _name = name;
            _description = description;
            _schema = schema;
            _safety = safety;
            _pluginKey = pluginKey;
            _confirm = confirm;
            _execute = execute;
        }

        public string Name { get { return _name; } }
        public string Description { get { return _description; } }
        public string ParametersJsonSchema { get { return _schema; } }
        public AiToolSafety Safety { get { return _safety; } }
        public string PluginKey { get { return _pluginKey; } }

        public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args)
        {
            if (_confirm != null)
                return _confirm(args ?? new Dictionary<string, object>());
            return null;
        }

        public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            return _execute(args ?? new Dictionary<string, object>(), progress, ct);
        }
    }

    public static class WorkspaceTools
    {
        public static IList<IAiTool> Create(IPluginHost host, PluginManager manager)
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new DelegateAiTool(
                "workspace_list_plugins",
                "列出当前已加载的所有内置与扩展插件、状态、支持的文件类型及快捷键。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ReadOnly,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (manager == null)
                        return AiToolResult.Fail("插件管理器未初始化。");
                    List<object> list = new List<object>();
                    StringBuilder sb = new StringBuilder();
                    IList<IToolPlugin> plugins = manager.Plugins;
                    sb.AppendLine("当前共加载 " + plugins.Count + " 个插件：");
                    for (int i = 0; i < plugins.Count; i++)
                    {
                        IToolPlugin p = plugins[i];
                        PluginDescriptor d = p.Descriptor;
                        string status = p.IsBusy ? "处理中" : (string.IsNullOrEmpty(p.StatusBadgeText) ? "就绪" : p.StatusBadgeText);
                        sb.AppendLine("• " + d.Name + " (" + d.Key + ") · " + PluginCategory.DisplayName(d.Category) + (string.IsNullOrEmpty(d.Shortcut) ? "" : " · " + d.Shortcut) + " · " + status);
                        Dictionary<string, object> row = new Dictionary<string, object>();
                        row["key"] = d.Key;
                        row["name"] = d.Name;
                        row["category"] = d.Category;
                        row["categoryName"] = PluginCategory.DisplayName(d.Category);
                        row["summary"] = d.Summary;
                        row["shortcut"] = d.Shortcut;
                        row["extensions"] = d.SupportedExtensions;
                        row["isExternal"] = d.IsExternal;
                        row["isBusy"] = p.IsBusy;
                        row["status"] = status;
                        list.Add(row);
                    }
                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["plugins"] = list;
                    data["count"] = plugins.Count;
                    return AiToolResult.Ok(sb.ToString().TrimEnd(), data);
                }));

            tools.Add(new DelegateAiTool(
                "workspace_navigate",
                "切换工作台当前显示的工具页面，例如 home（AI 工作台）、art（文版提取）、sn（流水码）、proof（包装校验）、dieline（包装刀线）或任意已加载插件 key。",
                "{\"type\":\"object\",\"properties\":{\"pluginKey\":{\"type\":\"string\",\"description\":\"目标插件 key，如 home / art / sn / proof / dieline\"}},\"required\":[\"pluginKey\"]}",
                AiToolSafety.AutoRun,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (host == null)
                        return AiToolResult.Fail("宿主窗口不可用。");
                    string key = AdapterArgs.GetString(args, "pluginKey", "key", "target");
                    if (string.IsNullOrWhiteSpace(key))
                        return AiToolResult.Fail("请提供 pluginKey（例如 home、art、sn、proof、dieline）。");
                    key = key.Trim();
                    string label = key;
                    if (string.Equals(key, "home", StringComparison.OrdinalIgnoreCase))
                    {
                        label = "首页";
                    }
                    else if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase))
                    {
                        label = "帮助中心";
                        string topicId = AdapterArgs.GetString(args, "topicId", "topic");
                        IPluginHostV2 v2 = host as IPluginHostV2;
                        AdapterArgs.RunOnUi(host, delegate
                        {
                            if (v2 != null) v2.OpenHelp(string.IsNullOrWhiteSpace(topicId) ? HelpTopicIds.QuickStart : topicId);
                            else host.Navigate("help");
                        });
                        AiToolResult helpRes = AiToolResult.Ok("已打开内置「帮助中心」。");
                        helpRes.NavigateKey = "help";
                        helpRes.NavigateLabel = "查看帮助中心";
                        helpRes.Data["pluginKey"] = "help";
                        return helpRes;
                    }
                    else if (manager != null)
                    {
                        IToolPlugin plugin = manager.Get(key);
                        if (plugin == null)
                            return AiToolResult.Fail("未找到插件：" + key);
                        label = plugin.Descriptor.Name;
                        key = plugin.Descriptor.Key;
                    }
                    AdapterArgs.RunOnUi(host, delegate { host.Navigate(key); });
                    AiToolResult res = AiToolResult.Ok("已切换到「" + label + "」。");
                    res.NavigateKey = key;
                    res.NavigateLabel = "打开" + label;
                    res.Data["pluginKey"] = key;
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "workspace_inspect_files",
                "检查本地文件（支持 PDF / AI 页数、物理尺寸、Illustrator PDF 兼容性）以及匹配的可用插件。",
                "{\"type\":\"object\",\"properties\":{\"paths\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"要检查的文件路径列表\"}},\"required\":[\"paths\"]}",
                AiToolSafety.ReadOnly,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string[] paths = AdapterArgs.GetStringArray(args, "paths", "path", "files");
                    if (paths.Length == 0)
                        return AiToolResult.Fail("请提供至少一个文件路径。");

                    List<object> items = new List<object>();
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < paths.Length; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        string p = paths[i];
                        Dictionary<string, object> info = InspectSingleFile(p, manager, ct);
                        items.Add(info);
                        string line = "• " + Path.GetFileName(p);
                        if ((bool)info["exists"])
                        {
                            line += " (" + info["sizeText"];
                            if (info.ContainsKey("pages"))
                                line += " · " + info["pages"] + " 页";
                            if (info.ContainsKey("pageSizeMm"))
                                line += " · " + info["pageSizeMm"];
                            line += ")";
                            if (info.ContainsKey("pdfError"))
                                line += " — " + info["pdfError"];
                        }
                        else
                        {
                            line += " — 文件不存在";
                        }
                        sb.AppendLine(line);
                    }
                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["files"] = items;
                    data["count"] = items.Count;
                    return AiToolResult.Ok(sb.ToString().TrimEnd(), data);
                }));

            tools.Add(new DelegateAiTool(
                "workspace_open_path",
                "在资源管理器或默认程序中打开输出目录或指定的文件/文件夹。",
                "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"description\":\"output 表示默认输出目录，也可传文件或文件夹路径\"}}}",
                AiToolSafety.AutoRun,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (host == null)
                        return AiToolResult.Fail("宿主窗口不可用。");
                    string target = AdapterArgs.GetString(args, "target", "path");
                    string resolved;
                    if (string.IsNullOrWhiteSpace(target) || string.Equals(target.Trim(), "output", StringComparison.OrdinalIgnoreCase))
                        resolved = host.OutputRoot;
                    else
                        resolved = target.Trim();

                    if (string.IsNullOrWhiteSpace(resolved))
                        return AiToolResult.Fail("目标路径为空。");

                    AdapterArgs.RunOnUi(host, delegate { host.OpenPath(resolved); });
                    AiToolResult res = AiToolResult.Ok("已打开：" + resolved);
                    res.OutputFolder = Directory.Exists(resolved) ? resolved : (Path.GetDirectoryName(resolved) ?? "");
                    res.Data["path"] = resolved;
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "ui_inspect_workspace",
                "查看整个软件的实时界面状态（当前窗口模式、主题、全部已打开标签、活动工具参数/工艺警告/队列文件），并在开启界面感知时截取当前工具画布的实时画面供视觉检查。",
                "{\"type\":\"object\",\"properties\":{\"captureImage\":{\"type\":\"boolean\",\"description\":\"是否同时截取当前界面画面（默认 true）\"},\"target\":{\"type\":\"string\",\"description\":\"active（仅当前工具工作区，默认）或 window（整个主窗口）\"},\"maxEdgePx\":{\"type\":\"integer\",\"description\":\"截图长边最大像素（默认 1152，范围 320-1920）\"}}}",
                AiToolSafety.ReadOnly,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    IAiWorkspaceInspector inspector = host as IAiWorkspaceInspector;
                    if (inspector == null)
                        return AiToolResult.Fail("当前宿主未启用实时界面视觉感知接口。");

                    SettingsStore st = host != null ? (host.GetSettings() as SettingsStore) : null;
                    bool visionAllowed = st == null || st.AiAllowWorkspaceVision;

                    bool captureImage = true;
                    bool parsedCap;
                    if (AdapterArgs.TryGetBool(args, out parsedCap, "captureImage", "screenshot", "withImage"))
                        captureImage = parsedCap;

                    string target = AdapterArgs.GetString(args, "target") ?? "active";
                    int maxEdge = 1152;
                    int parsedMax;
                    if (AdapterArgs.TryGetInt(args, out parsedMax, "maxEdgePx", "maxEdge") && parsedMax > 0)
                        maxEdge = parsedMax;

                    Dictionary<string, object> state = inspector.CaptureLiveWorkspaceState();
                    string summary = inspector.FormatLiveWorkspaceContextForPrompt();
                    if (string.IsNullOrWhiteSpace(summary))
                        summary = "已读取当前工作区状态。";

                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["workspaceState"] = state ?? new Dictionary<string, object>();
                    data["summary"] = summary;
                    data["visionAllowed"] = visionAllowed;

                    AiToolResult res = AiToolResult.Ok(summary, data);
                    string activeKey = state != null && state.ContainsKey("activePluginKey")
                        ? Convert.ToString(state["activePluginKey"], CultureInfo.InvariantCulture)
                        : "";
                    if (!string.IsNullOrWhiteSpace(activeKey) && !string.Equals(activeKey, "home", StringComparison.OrdinalIgnoreCase))
                    {
                        res.NavigateKey = activeKey;
                        res.NavigateLabel = "查看当前工具";
                    }

                    if (captureImage)
                    {
                        if (!visionAllowed)
                        {
                            data["screenshotSkipped"] = "已在设置中关闭界面视觉感知";
                        }
                        else
                        {
                            AiUiScreenshot shot = inspector.CaptureWorkspaceScreenshot(target, maxEdge);
                            if (shot != null && shot.Success)
                            {
                                data["screenshotPath"] = shot.FilePath;
                                data["screenshotBase64"] = shot.Base64Jpeg;
                                data["screenshotMime"] = string.IsNullOrEmpty(shot.MimeType) ? "image/jpeg" : shot.MimeType;
                                data["screenshotWidth"] = shot.Width;
                                data["screenshotHeight"] = shot.Height;
                                data["screenshotCaption"] = shot.Caption;
                                if (!string.IsNullOrWhiteSpace(shot.FilePath))
                                    res.PreviewPaths.Add(shot.FilePath);
                                res.Message = summary + "\n已截取当前画面：" + shot.Caption;
                            }
                            else if (shot != null && !string.IsNullOrWhiteSpace(shot.Error))
                            {
                                data["screenshotError"] = shot.Error;
                            }
                        }
                    }

                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "workspace_set_theme",
                "切换软件的深色 / 浅色外观主题（dark 深色 / light 浅色 / toggle 切换）。",
                "{\"type\":\"object\",\"properties\":{\"theme\":{\"type\":\"string\",\"description\":\"dark / light / toggle\"}},\"required\":[\"theme\"]}",
                AiToolSafety.AutoRun,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    IAiWorkspaceInspector inspector = host as IAiWorkspaceInspector;
                    if (inspector == null)
                        return AiToolResult.Fail("宿主窗口不支持切换主题。");

                    string theme = (AdapterArgs.GetString(args, "theme", "mode") ?? "toggle").Trim();
                    inspector.SetThemeMode(theme);
                    Dictionary<string, object> state = inspector.CaptureLiveWorkspaceState();
                    string nowName = state != null && state.ContainsKey("themeName") ? Convert.ToString(state["themeName"]) : "";
                    string nowKey = state != null && state.ContainsKey("theme") ? Convert.ToString(state["theme"]) : "";

                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["theme"] = nowKey;
                    data["themeName"] = nowName;
                    return AiToolResult.Ok("已切换为" + (string.IsNullOrEmpty(nowName) ? "目标" : nowName) + "主题。", data);
                }));

            tools.Add(new DelegateAiTool(
                "workspace_manage_tabs",
                "管理工作区抽屉与多任务标签页：列出已开标签(list)、切换标签(switch)、新建独立任务标签(new)、关闭标签(close)、展开工作区(expand)或收起工具抽屉(collapse)。",
                "{\"type\":\"object\",\"properties\":{\"action\":{\"type\":\"string\",\"description\":\"list / switch / new / close / expand / collapse\"},\"pluginKey\":{\"type\":\"string\",\"description\":\"目标工具 key，如 art / sn / proof / dieline / home\"},\"taskId\":{\"type\":\"string\",\"description\":\"指定任务标签 ID（switch / close 可选）\"}},\"required\":[\"action\"]}",
                AiToolSafety.AutoRun,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    IAiWorkspaceInspector inspector = host as IAiWorkspaceInspector;
                    if (inspector == null)
                        return AiToolResult.Fail("宿主窗口不支持标签页管理。");

                    string action = AdapterArgs.GetString(args, "action", "op") ?? "list";
                    string pluginKey = AdapterArgs.GetString(args, "pluginKey", "key", "tool");
                    string taskId = AdapterArgs.GetString(args, "taskId", "id");

                    Dictionary<string, object> data = inspector.ManageWorkspaceTabs(action, pluginKey, taskId);
                    bool ok = data != null && data.ContainsKey("success") && Convert.ToBoolean(data["success"]);
                    string msg = data != null && data.ContainsKey("message") ? Convert.ToString(data["message"]) : "操作已完成。";
                    AiToolResult res = ok ? AiToolResult.Ok(msg, data) : AiToolResult.Fail(msg);
                    if (data != null && data.ContainsKey("activePluginKey"))
                    {
                        string nav = Convert.ToString(data["activePluginKey"]);
                        if (!string.IsNullOrWhiteSpace(nav) && !string.Equals(nav, "home", StringComparison.OrdinalIgnoreCase))
                            res.NavigateKey = nav;
                    }
                    if (data != null && data.ContainsKey("activeTaskId"))
                        res.TargetTaskId = Convert.ToString(data["activeTaskId"]);
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "workspace_open_settings_or_help",
                "直接打开软件的「设置」窗口（可指定分区如 ai-image（图像引擎配置）或插件设置页）或内置离线「帮助中心」（可定位具体工具专题）。",
                "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\",\"description\":\"settings（设置窗口）或 help（帮助中心）\"},\"sectionKey\":{\"type\":\"string\",\"description\":\"设置分区：appearance / files / shortcuts / ai-connection / ai-image（图像引擎配置） / ai-policy / plugins / about\"},\"pluginKey\":{\"type\":\"string\",\"description\":\"插件设置子页 key：art / sn / proof / dieline\"},\"topicId\":{\"type\":\"string\",\"description\":\"帮助专题 ID：quickstart / home / art / sn / proof / dieline / shortcuts\"}},\"required\":[\"target\"]}",
                AiToolSafety.AutoRun,
                "home",
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    IPluginHostV2 v2 = host as IPluginHostV2;
                    if (v2 == null)
                        return AiToolResult.Fail("宿主窗口不可用。");

                    string target = (AdapterArgs.GetString(args, "target") ?? "help").Trim().ToLowerInvariant();
                    if (target == "settings" || target == "setting" || target == "设置")
                    {
                        string sec = AdapterArgs.GetString(args, "sectionKey", "section");
                        string pKey = AdapterArgs.GetString(args, "pluginKey", "plugin");
                        AdapterArgs.RunOnUi(host, delegate { v2.OpenSettings(sec, pKey); });
                        Dictionary<string, object> d = new Dictionary<string, object>();
                        d["target"] = "settings";
                        d["sectionKey"] = sec ?? "";
                        d["pluginKey"] = pKey ?? "";
                        return AiToolResult.Ok("已打开独立设置窗口。", d);
                    }
                    else
                    {
                        string topic = AdapterArgs.GetString(args, "topicId", "topic", "pluginKey") ?? HelpTopicIds.QuickStart;
                        AdapterArgs.RunOnUi(host, delegate { v2.OpenHelp(topic); });
                        Dictionary<string, object> d = new Dictionary<string, object>();
                        d["target"] = "help";
                        d["topicId"] = topic;
                        AiToolResult res = AiToolResult.Ok("已打开离线帮助中心（专题：" + topic + "）。", d);
                        res.NavigateKey = "help";
                        return res;
                    }
                }));

            return tools;
        }

        private static Dictionary<string, object> InspectSingleFile(string path, PluginManager manager, CancellationToken ct)
        {
            Dictionary<string, object> info = new Dictionary<string, object>();
            info["path"] = path;
            info["name"] = Path.GetFileName(path);
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            info["extension"] = ext;

            if (Directory.Exists(path))
            {
                info["exists"] = true;
                info["isDirectory"] = true;
                string[] pdfs = new string[0];
                try { pdfs = Directory.GetFiles(path, "*.pdf"); } catch { }
                info["sizeText"] = "文件夹 · " + pdfs.Length + " 份 PDF";
                info["pdfCount"] = pdfs.Length;
                return info;
            }

            if (!File.Exists(path))
            {
                info["exists"] = false;
                return info;
            }

            FileInfo fi = new FileInfo(path);
            info["exists"] = true;
            info["isDirectory"] = false;
            info["bytes"] = fi.Length;
            info["sizeText"] = FormatSize(fi.Length);

            if (ext == ".pdf" || ext == ".ai")
            {
                try
                {
                    int pageCount = 0;
                    string firstPageSize = "";
                    bool hasPdfContent = true;
                    Pdf.ReadProof(path, path, delegate(Pdf.ProofDoc a, Pdf.ProofDoc b)
                    {
                        pageCount = a.Pages;
                        using (Pdf.ProofPage first = a.Open(0))
                        {
                            firstPageSize = first.Size;
                        }
                    }, ct);
                    info["pages"] = pageCount;
                    info["pageSizeMm"] = firstPageSize;
                    info["pdfCompatible"] = hasPdfContent;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    info["pdfCompatible"] = false;
                    info["pdfError"] = ex.GetBaseException().Message;
                }
            }

            if (manager != null)
            {
                IList<IToolPlugin> matched = manager.FindMatchingFilePlugins(new string[] { path });
                List<string> keys = new List<string>();
                for (int i = 0; i < matched.Count; i++)
                    keys.Add(matched[i].Descriptor.Key);
                info["matchedPlugins"] = keys;
            }

            return info;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        }
    }

    public sealed class ArtToolPlugin : ToolPluginBase
    {
        private readonly PluginDescriptor _descriptor;
        private IPluginHost _host;
        private IArtBridge _bridge;

        public ArtToolPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = "art",
                Name = "文版提取",
                Category = PluginCategory.Prepress,
                Summary = "提取 PDF 键位与 Logo，校正轮廓并批量导出。",
                IconGeoKey = "IconGeoArt",
                EmptyIconGeoKey = "IconGeoKeyboard",
                EmptyHintText = "拖入或添加 PDF 文版开始提取",
                AccentKey = "AccentArt",
                Shortcut = "Ctrl+2",
                HelpTopicId = HelpTopicIds.Art,
                Keywords = new string[] { "pdf", "键位", "logo", "文版", "提取", "矢量", "svg", "png", "丝印" },
                SupportedExtensions = new string[] { ".pdf" },
                Order = 10,
                Version = "1.2.0",
                IsExternal = false,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        public override PluginDescriptor Descriptor { get { return _descriptor; } }

        public override void Initialize(IPluginHost host)
        {
            base.Initialize(host);
            _host = host;
            _bridge = host as IArtBridge;
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new ExtractorSession(context);
        }

        public override FrameworkElement CreateView()
        {
            if (HostV2 != null)
            {
                IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                if (s != null) return s.View;
            }
            if (_bridge != null)
                return _bridge.GetEditorView();
            return base.CreateView();
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            return SettingsStore.GetBuiltInPluginSettingSchemas(_descriptor.Key);
        }

        public override Dictionary<string, object> GetFactoryDefaults()
        {
            return SettingsStore.GetFactoryPluginDefaults(_descriptor.Key);
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            return SettingsStore.ValidateBuiltInPluginDefaults(_descriptor.Key, candidate);
        }

        public override bool IsBusy
        {
            get
            {
                if (base.IsBusy) return true;
                return _bridge != null && _bridge.IsBusy;
            }
        }

        public override string StatusBadgeText
        {
            get
            {
                if (IsBusy)
                    return "导出中";
                if (_bridge != null)
                {
                    int count = _bridge.ItemCount;
                    return count > 0 ? count + " 份文版" : "";
                }
                return "";
            }
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (Directory.Exists(p) || _descriptor.MatchesExtension(p))
                    return true;
            }
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;
            if (HostV2 != null)
            {
                AdapterArgs.RunOnUi(_host, delegate
                {
                    IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                    if (s != null && s.CanAcceptFiles(paths)) s.AcceptFiles(paths);
                });
                return;
            }
            if (_bridge == null) return;
            AdapterArgs.RunOnUi(_host, delegate
            {
                _bridge.AddFiles(paths);
                if (_host != null)
                    _host.Navigate(_descriptor.Key);
            });
        }

        public override void StopCurrentWork()
        {
            base.StopCurrentWork();
            if (_bridge != null)
                AdapterArgs.RunOnUi(_host, delegate { _bridge.StopExport(); });
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new DelegateAiTool(
                "art_load_files",
                "将一份或多份 PDF 文版（或包含 PDF 的文件夹）加入文版提取队列。",
                "{\"type\":\"object\",\"properties\":{\"paths\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"PDF 文件或文件夹路径列表\"}},\"required\":[\"paths\"]}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("文版提取模块未绑定到当前窗口。");
                    string[] paths = AdapterArgs.GetStringArray(args, "paths", "path", "files");
                    if (paths.Length == 0)
                        return AiToolResult.Fail("请提供要加载的 PDF 文件或文件夹路径。");
                    int before = 0;
                    int after = 0;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        before = _bridge.ItemCount;
                        _bridge.AddFiles(paths);
                        after = _bridge.ItemCount;
                    });
                    int added = Math.Max(0, after - before);
                    AiToolResult res = AiToolResult.Ok("已加入 " + added + " 份 PDF，当前队列共 " + after + " 份文版。");
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开文版提取";
                    res.Data["added"] = added;
                    res.Data["total"] = after;
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "art_configure",
                "配置文版提取导出参数与预览视图：倍率(1/5/10/20)、配色(0自动/1黑底白字/2透黑/3透白/4白底黑字)、页面范围(0自动/1..3)、视图模式(source原页/keys键位图/logo)、反色预览、分离Logo、位置坐标、平滑描边、按文件建目录、输出目录。",
                "{\"type\":\"object\",\"properties\":{\"scale\":{\"type\":\"integer\",\"description\":\"导出倍率: 20/10/5/1\"},\"style\":{\"type\":\"integer\",\"description\":\"默认配色: 0自动 1黑底白字 2透明底黑字 3透明底白字 4白底黑字\"},\"page\":{\"type\":\"integer\",\"description\":\"页面范围: 0自动识别 1/2/3指定页\"},\"viewMode\":{\"type\":\"string\",\"description\":\"预览视图：source(原页) / keys(键位图) / logo\"},\"splitLogo\":{\"type\":\"boolean\"},\"positions\":{\"type\":\"boolean\"},\"smooth\":{\"type\":\"boolean\"},\"folders\":{\"type\":\"boolean\"},\"outputRoot\":{\"type\":\"string\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("文版提取模块未绑定到当前窗口。");
                    int iv;
                    bool bv;
                    int? page = AdapterArgs.TryGetInt(args, out iv, "page", "pageScope") ? (int?)Math.Max(0, Math.Min(3, iv)) : null;
                    int? scale = AdapterArgs.TryGetInt(args, out iv, "scale") ? (int?)AdapterArgs.MapArtScale(iv) : null;
                    int? style = AdapterArgs.TryGetInt(args, out iv, "style", "ink") ? (int?)Math.Max(0, Math.Min(4, iv)) : null;
                    bool? splitLogo = AdapterArgs.TryGetBool(args, out bv, "splitLogo", "split") ? (bool?)bv : null;
                    bool? smooth = AdapterArgs.TryGetBool(args, out bv, "smooth") ? (bool?)bv : null;
                    bool? folders = AdapterArgs.TryGetBool(args, out bv, "folders") ? (bool?)bv : null;
                    bool? positions = AdapterArgs.TryGetBool(args, out bv, "positions") ? (bool?)bv : null;
                    string outputRoot = AdapterArgs.GetString(args, "outputRoot", "outputDir");
                    string viewMode = AdapterArgs.GetString(args, "viewMode", "view", "mode");

                    Dictionary<string, object> snapshot = null;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        _bridge.Configure(page, scale, style, splitLogo, smooth, folders, positions, outputRoot);
                        if (!string.IsNullOrWhiteSpace(viewMode) && HostV2 != null)
                        {
                            ExtractorSession extSess = HostV2.OpenOrFocusTool(_descriptor.Key) as ExtractorSession;
                            if (extSess != null && extSess.ExtractorView != null)
                            {
                                string vm = viewMode.Trim().ToLowerInvariant();
                                string radioName = (vm == "source" || vm == "original" || vm == "原页") ? "Source"
                                    : ((vm == "logo" || vm == "标志") ? "Logo" : "Keys");
                                var rb = extSess.ExtractorView.Get<System.Windows.Controls.RadioButton>(radioName);
                                if (rb != null) rb.IsChecked = true;
                            }
                        }
                        snapshot = _bridge.InspectQueue();
                    });

                    AiToolResult res = AiToolResult.Ok("已更新文版提取参数。");
                    res.Data = snapshot ?? new Dictionary<string, object>();
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开文版提取";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "art_inspect_queue",
                "查看文版提取队列中的所有文件、识别状态及当前批量导出参数。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ReadOnly,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("文版提取模块未绑定到当前窗口。");
                    Dictionary<string, object> info = AdapterArgs.RunOnUi(_host, delegate { return _bridge.InspectQueue(); });
                    int count = info.ContainsKey("itemCount") ? Convert.ToInt32(info["itemCount"], CultureInfo.InvariantCulture) : 0;
                    int scale = info.ContainsKey("scale") ? Convert.ToInt32(info["scale"], CultureInfo.InvariantCulture) : 20;
                    int style = info.ContainsKey("style") ? Convert.ToInt32(info["style"], CultureInfo.InvariantCulture) : 0;
                    string msg = count == 0
                        ? "文版提取队列当前为空（" + scale + "× · " + AdapterArgs.ArtStyleName(style) + "）。"
                        : "文版提取队列共 " + count + " 份文版（" + scale + "× · " + AdapterArgs.ArtStyleName(style) + "）。";
                    AiToolResult res = AiToolResult.Ok(msg, info);
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开文版提取";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "art_run_export",
                "执行文版提取批量导出，将键位图和独立 Logo 输出到目标目录（写入文件，默认需用户确认）。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ConfirmBeforeWrite,
                _descriptor.Key,
                delegate(Dictionary<string, object> args)
                {
                    AiConfirmationSpec spec = new AiConfirmationSpec
                    {
                        Title = "确认执行文版批量导出",
                        ConfirmLabel = "开始导出",
                        CancelLabel = "取消"
                    };
                    if (_bridge != null)
                    {
                        Dictionary<string, object> info = AdapterArgs.RunOnUi(_host, delegate { return _bridge.InspectQueue(); });
                        int count = info.ContainsKey("itemCount") ? Convert.ToInt32(info["itemCount"], CultureInfo.InvariantCulture) : 0;
                        int scale = info.ContainsKey("scale") ? Convert.ToInt32(info["scale"], CultureInfo.InvariantCulture) : 20;
                        int style = info.ContainsKey("style") ? Convert.ToInt32(info["style"], CultureInfo.InvariantCulture) : 0;
                        string outRoot = info.ContainsKey("outputRoot") ? Convert.ToString(info["outputRoot"]) : "";
                        bool split = info.ContainsKey("splitLogo") && Convert.ToBoolean(info["splitLogo"]);
                        spec.Summary = "即将导出队列中的 " + count + " 份 PDF 文版。";
                        spec.Details["文件数量"] = count + " 份";
                        spec.Details["导出倍率"] = scale + "×";
                        spec.Details["默认配色"] = AdapterArgs.ArtStyleName(style);
                        spec.Details["分离 Logo"] = split ? "开启" : "关闭";
                        spec.Details["输出目录"] = outRoot;
                    }
                    else
                    {
                        spec.Summary = "即将执行文版提取批量导出。";
                    }
                    return spec;
                },
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string boundTaskId = AdapterArgs.GetString(args, "_targetTaskId", "targetTaskId");
                    if (!string.IsNullOrWhiteSpace(boundTaskId) && HostV2 != null)
                    {
                        IToolTaskSession target = HostV2.GetTaskSession(boundTaskId.Trim());
                        if (target == null)
                            return AiToolResult.Fail("原绑定的文版提取任务已关闭，本次操作已失效。");
                        AiToolResult directRes = target.ExecuteAiCommand("art_run_export", args, progress, ct);
                        if (directRes != null)
                        {
                            directRes.TargetTaskId = target.TaskId;
                            directRes.NavigateKey = _descriptor.Key;
                            directRes.NavigateLabel = "查看任务";
                            return directRes;
                        }
                    }

                    if (_bridge == null)
                        return AiToolResult.Fail("文版提取模块未绑定到当前窗口。");
                    int count = AdapterArgs.RunOnUi(_host, delegate { return _bridge.ItemCount; });
                    if (count == 0)
                        return AiToolResult.Fail("文版提取队列为空，请先加载 PDF 文件。");

                    if (progress != null)
                        progress("正在启动文版批量导出…");
                    Dictionary<string, object> summary = AdapterArgs.AwaitOnHost(
                        _host,
                        delegate { return _bridge.RunExportAsync(progress, ct); },
                        ct);

                    string dest = summary != null && summary.ContainsKey("outputDir") ? Convert.ToString(summary["outputDir"]) : "";
                    int errors = summary != null && summary.ContainsKey("errors") ? Convert.ToInt32(summary["errors"], CultureInfo.InvariantCulture) : 0;
                    string msg = summary != null && summary.ContainsKey("status") ? Convert.ToString(summary["status"]) : "文版导出已完成。";
                    AiToolResult res = errors > 0 ? AiToolResult.Fail(msg) : AiToolResult.Ok(msg, summary);
                    res.OutputFolder = dest;
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "查看任务";
                    if (HostV2 != null && HostV2.PluginManager != null)
                    {
                        IToolTaskSession active = HostV2.PluginManager.GetMostRecentSession(_descriptor.Key);
                        if (active != null) res.TargetTaskId = active.TaskId;
                    }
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
                }));

            return tools;
        }
    }

    public sealed class SerialToolPlugin : ToolPluginBase
    {
        private readonly PluginDescriptor _descriptor;
        private IPluginHost _host;
        private ISerialBridge _bridge;
        private SerialTool.Studio _ownedStudio;

        public SerialToolPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = "sn",
                Name = "流水码",
                Category = PluginCategory.Labeling,
                Summary = "编排连续编号，生成条码、印刷稿和矢量刀线。",
                IconGeoKey = "IconGeoSerial",
                EmptyIconGeoKey = "IconGeoBarcode",
                EmptyHintText = "设置编码与排版参数实时生成条码预览",
                AccentKey = "AccentSerial",
                Shortcut = "Ctrl+3",
                HelpTopicId = HelpTopicIds.Serial,
                Keywords = new string[] { "条码", "流水码", "序列号", "code128", "ean", "itf", "刀线", "upc" },
                SupportedExtensions = new string[0],
                Order = 20,
                Version = "1.2.0",
                IsExternal = false,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        public override PluginDescriptor Descriptor { get { return _descriptor; } }

        public override void Initialize(IPluginHost host)
        {
            base.Initialize(host);
            _host = host;
            _bridge = host as ISerialBridge;
            SerialTool.Studio.LoadCodec();
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new SerialTool.SerialTaskSession(context);
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            return SettingsStore.GetBuiltInPluginSettingSchemas(_descriptor.Key);
        }

        public override Dictionary<string, object> GetFactoryDefaults()
        {
            return SettingsStore.GetFactoryPluginDefaults(_descriptor.Key);
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            return SettingsStore.ValidateBuiltInPluginDefaults(_descriptor.Key, candidate);
        }

        private ISerialBridge GetBridge()
        {
            if (_bridge != null)
                return _bridge;
            if (_ownedStudio == null)
            {
                _ownedStudio = AdapterArgs.RunOnUi(_host, delegate
                {
                    Window owner = _host != null ? _host.OwnerWindow : null;
                    string root = _host != null ? _host.OutputRoot : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "输出");
                    return new SerialTool.Studio(owner, root);
                });
            }
            return new OwnedSerialBridge(_ownedStudio);
        }

        public override FrameworkElement CreateView()
        {
            if (HostV2 != null)
            {
                IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                if (s != null) return s.View;
            }
            return GetBridge().GetView();
        }

        public override bool IsBusy
        {
            get
            {
                if (base.IsBusy) return true;
                if (_bridge != null) return _bridge.IsBusy;
                if (_ownedStudio != null) return _ownedStudio.Busy;
                return false;
            }
        }

        public override string StatusBadgeText
        {
            get
            {
                if (IsBusy) return "生成中";
                return "";
            }
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
        }

        public override void StopCurrentWork()
        {
            base.StopCurrentWork();
            if (_bridge != null)
                AdapterArgs.RunOnUi(_host, delegate { _bridge.Stop(); });
            else if (_ownedStudio != null)
                AdapterArgs.RunOnUi(_host, delegate { _ownedStudio.Stop(); });
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new DelegateAiTool(
                "serial_configure",
                "配置流水码参数并刷新实时预览：7种条码类型(0:Code128,1:Code39,2:Code93,3:ITF,4:EAN-13,5:EAN-8,6:UPC-A)、型号/年月/颜色、起止号/数量/位数、每箱/列数、单码尺寸、整版尺寸、单码/整版刀线及整版/单码预览切换。",
                "{\"type\":\"object\",\"properties\":{\"format\":{\"type\":\"integer\",\"description\":\"0:Code128 1:Code39 2:Code93 3:ITF 4:EAN-13 5:EAN-8 6:UPC-A\"},\"model\":{\"type\":\"string\"},\"month\":{\"type\":\"string\"},\"color\":{\"type\":\"string\"},\"start\":{\"type\":\"integer\"},\"end\":{\"type\":\"integer\"},\"count\":{\"type\":\"integer\"},\"digits\":{\"type\":\"integer\"},\"perBox\":{\"type\":\"integer\"},\"columns\":{\"type\":\"integer\"},\"width\":{\"type\":\"number\"},\"height\":{\"type\":\"number\"},\"gapX\":{\"type\":\"number\"},\"gapY\":{\"type\":\"number\"},\"margin\":{\"type\":\"number\"},\"font\":{\"type\":\"number\"},\"label\":{\"type\":\"boolean\"},\"svg\":{\"type\":\"boolean\"},\"fixedSheet\":{\"type\":\"boolean\"},\"totalW\":{\"type\":\"number\"},\"totalH\":{\"type\":\"number\"},\"cut\":{\"type\":\"integer\",\"description\":\"0无刀线 1单码刀线 2整版刀线\"},\"padding\":{\"type\":\"number\"},\"stroke\":{\"type\":\"number\"},\"extension\":{\"type\":\"number\"},\"viewMode\":{\"type\":\"string\",\"description\":\"sheet(整版) 或 single(单码)\"},\"outputRoot\":{\"type\":\"string\"},\"numericDefaults\":{\"type\":\"boolean\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    ISerialBridge bridge = GetBridge();
                    string validationError = null;
                    Dictionary<string, object> data = null;

                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        bool numDef;
                        if (AdapterArgs.TryGetBool(args, out numDef, "numericDefaults") && numDef)
                            bridge.LoadDefaults(true);

                        SerialTool.Job spec;
                        try { spec = bridge.BuildSpec(); }
                        catch { spec = new SerialTool.Job(); }

                        object fmtObj = AdapterArgs.Find(args, "format", "type", "barcodeType");
                        if (fmtObj != null) spec.Format = AdapterArgs.ParseSerialFormat(fmtObj, spec.Format);
                        string s;
                        if ((s = AdapterArgs.GetString(args, "model")) != null) spec.Model = s.Trim();
                        if ((s = AdapterArgs.GetString(args, "month")) != null) spec.Month = s.Trim();
                        if ((s = AdapterArgs.GetString(args, "color")) != null) spec.Color = s.Trim();

                        long lv;
                        int iv;
                        double dv;
                        bool bv;
                        if (AdapterArgs.TryGetLong(args, out lv, "start")) spec.Start = lv;
                        if (AdapterArgs.TryGetInt(args, out iv, "count")) spec.Count = iv;
                        else if (AdapterArgs.TryGetLong(args, out lv, "end") && lv >= spec.Start)
                            spec.Count = (int)Math.Min(100000, lv - spec.Start + 1);
                        if (AdapterArgs.TryGetInt(args, out iv, "digits")) spec.Digits = iv;
                        if (AdapterArgs.TryGetInt(args, out iv, "perBox")) spec.PerBox = iv;
                        if (AdapterArgs.TryGetInt(args, out iv, "columns", "cols")) spec.Columns = iv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "width", "w")) spec.Width = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "height", "h")) spec.Height = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "gapX", "dx")) spec.GapX = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "gapY", "dy")) spec.GapY = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "margin")) spec.Margin = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "font")) spec.Font = dv;
                        if (AdapterArgs.TryGetBool(args, out bv, "label")) spec.Label = bv;
                        if (AdapterArgs.TryGetBool(args, out bv, "svg")) spec.Svg = bv;
                        if (AdapterArgs.TryGetBool(args, out bv, "fixedSheet")) spec.FixedSheet = bv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "totalW", "tw")) spec.TotalW = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "totalH", "th")) spec.TotalH = dv;

                        object cutObj = AdapterArgs.Find(args, "cut", "dieCut");
                        if (cutObj != null) spec.Cut = AdapterArgs.ParseCutMode(cutObj, spec.Cut);
                        if (AdapterArgs.TryGetDouble(args, out dv, "padding", "pad")) spec.Padding = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "stroke")) spec.Stroke = dv;
                        if (AdapterArgs.TryGetDouble(args, out dv, "extension")) spec.Extension = dv;

                        string outRoot = AdapterArgs.GetString(args, "outputRoot", "outputDir");
                        if (!string.IsNullOrWhiteSpace(outRoot))
                            bridge.OutputRoot = outRoot.Trim();

                        string vmArg = AdapterArgs.GetString(args, "viewMode", "previewMode");
                        double zoomArg;
                        bool hasZoom = AdapterArgs.TryGetDouble(args, out zoomArg, "zoom");
                        if ((!string.IsNullOrWhiteSpace(vmArg) || hasZoom) && HostV2 != null)
                        {
                            SerialTool.SerialTaskSession snSess = HostV2.OpenOrFocusTool(_descriptor.Key) as SerialTool.SerialTaskSession;
                            if (snSess != null && snSess.Studio != null)
                            {
                                if (!string.IsNullOrWhiteSpace(vmArg))
                                {
                                    string vm = vmArg.Trim().ToLowerInvariant();
                                    bool wantSingle = (vm == "single" || vm == "单码" || vm == "单个");
                                    snSess.Studio.SetPreviewMode(wantSingle);
                                }
                                if (hasZoom && zoomArg > 0)
                                {
                                    snSess.Studio.SetPreviewZoom(zoomArg);
                                }
                            }
                        }

                        object missObj = AdapterArgs.Find(args, "missingFields");
                        string[] missingArr = missObj != null ? AdapterArgs.GetStringArray(args, "missingFields") : new string[0];
                        if (missingArr.Length > 0 && HostV2 != null)
                        {
                            ToolPrefillPayload pre = new ToolPrefillPayload
                            {
                                PluginKey = _descriptor.Key,
                                Parameters = OutputPathGuard.CloneDictionary(args),
                                OpenNewTask = false
                            };
                            for (int m = 0; m < missingArr.Length; m++)
                                pre.MarkMissing(missingArr[m], "请填写生成数量后再执行导出。");
                            IToolTaskSession sess = HostV2.OpenOrFocusTool(_descriptor.Key);
                            if (sess != null) sess.ApplyPrefill(pre);
                            validationError = "缺少必填参数（" + string.Join("、", missingArr) + "），请在面板补齐后执行。";
                            data = DescribeJob(spec, bridge.OutputRoot, bridge.LastOutputDir, false, validationError);
                            return;
                        }

                        bridge.ApplySpec(spec, true);

                        try
                        {
                            SerialTool.Job verified = bridge.BuildSpec();
                            data = DescribeJob(verified, bridge.OutputRoot, bridge.LastOutputDir, true, "");
                        }
                        catch (Exception ex)
                        {
                            validationError = ex.Message;
                            data = DescribeJob(spec, bridge.OutputRoot, bridge.LastOutputDir, false, validationError);
                        }
                    });

                    AiToolResult res;
                    if (!string.IsNullOrEmpty(validationError))
                    {
                        res = AiToolResult.Fail("参数已填入面板，但校验未通过：" + validationError);
                        res.Data = data;
                    }
                    else
                    {
                        string summary = "已更新流水码参数：" + data["formatName"] + " · " + data["count"] + " 个 · " + data["boxes"] + " 箱 · " + data["pages"] + " 页（首码 " + data["firstCode"] + "）。";
                        res = AiToolResult.Ok(summary, data);
                    }
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开流水码";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "serial_inspect_spec",
                "检查当前流水码规格，执行 Job.Validate()，返回首尾编码、箱数、页数、排版与刀线尺寸。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ReadOnly,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    ISerialBridge bridge = GetBridge();
                    Dictionary<string, object> data = null;
                    string err = null;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        try
                        {
                            SerialTool.Job spec = bridge.BuildSpec();
                            data = DescribeJob(spec, bridge.OutputRoot, bridge.LastOutputDir, true, "");
                        }
                        catch (Exception ex)
                        {
                            err = ex.Message;
                            data = new Dictionary<string, object>();
                            data["valid"] = false;
                            data["error"] = err;
                            data["outputRoot"] = bridge.OutputRoot;
                        }
                    });

                    AiToolResult res;
                    if (err != null)
                        res = AiToolResult.Fail("当前规格校验未通过：" + err);
                    else
                    {
                        string msg = data["formatName"] + " · 共 " + data["count"] + " 个（" + data["firstCode"] + " – " + data["lastCode"] + "）· "
                            + data["boxes"] + " 箱 · " + data["pages"] + " 页 · 画布 " + data["pageW"] + "×" + data["pageH"] + " mm · " + AdapterArgs.SerialCutName((int)data["cut"]);
                        res = AiToolResult.Ok(msg, data);
                    }
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开流水码";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "serial_run_export",
                "生成并导出流水码 PDF/SVG 印刷稿、矢量刀线与编号清单（写入文件，默认需用户确认，执行前预检 Job.Validate()）。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ConfirmBeforeWrite,
                _descriptor.Key,
                delegate(Dictionary<string, object> args)
                {
                    ISerialBridge bridge = GetBridge();
                    AiConfirmationSpec confirm = new AiConfirmationSpec
                    {
                        Title = "确认生成并导出流水码",
                        ConfirmLabel = "生成并导出",
                        CancelLabel = "取消"
                    };
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        try
                        {
                            SerialTool.Job spec = bridge.BuildSpec();
                            confirm.Summary = "即将导出 " + spec.Count + " 个 " + spec.Name + " 条码（" + spec.Boxes + " 箱 / " + spec.Pages + " 页）。";
                            confirm.Details["条码类型"] = spec.Name;
                            confirm.Details["首尾编码"] = spec.Code(0) + "  –  " + spec.Code(spec.Count - 1);
                            confirm.Details["数量 / 箱 / 页"] = spec.Count + " 个 / " + spec.Boxes + " 箱 / " + spec.Pages + " 页";
                            confirm.Details["画布尺寸"] = SerialTool.Job.F(spec.PageW) + " × " + SerialTool.Job.F(spec.PageH) + " mm";
                            confirm.Details["刀线模式"] = AdapterArgs.SerialCutName(spec.Cut);
                            confirm.Details["输出目录"] = bridge.OutputRoot;
                        }
                        catch (Exception ex)
                        {
                            confirm.Summary = "参数校验未通过：" + ex.Message;
                            confirm.Details["校验提示"] = ex.Message;
                        }
                    });
                    return confirm;
                },
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string boundTaskId = AdapterArgs.GetString(args, "_targetTaskId", "targetTaskId");
                    if (!string.IsNullOrWhiteSpace(boundTaskId) && HostV2 != null)
                    {
                        IToolTaskSession target = HostV2.GetTaskSession(boundTaskId.Trim());
                        if (target == null)
                            return AiToolResult.Fail("原绑定的流水码任务已关闭，本次操作已失效。");
                        AiToolResult directRes = target.ExecuteAiCommand("serial_run_export", args, progress, ct);
                        if (directRes != null)
                        {
                            directRes.TargetTaskId = target.TaskId;
                            directRes.NavigateKey = _descriptor.Key;
                            directRes.NavigateLabel = "查看任务";
                            return directRes;
                        }
                    }

                    ISerialBridge bridge = GetBridge();
                    SerialTool.Job spec = null;
                    string err = null;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        try { spec = bridge.BuildSpec(); }
                        catch (Exception ex) { err = ex.Message; }
                    });
                    if (err != null)
                        return AiToolResult.Fail("导出已阻止，参数校验未通过：" + err);

                    if (progress != null)
                        progress("正在生成流水码 " + spec.Count + " 个（" + spec.Pages + " 页）…");

                    string outDir = AdapterArgs.AwaitOnHost(
                        _host,
                        delegate
                        {
                            return bridge.ExportAsync(true, delegate(int done, int total)
                            {
                                if (progress != null)
                                    progress("正在生成 " + done + " / " + total + " 页");
                            }, ct);
                        },
                        ct);

                    Dictionary<string, object> data = DescribeJob(spec, bridge.OutputRoot, outDir, true, "");
                    AiToolResult res = AiToolResult.Ok("导出成功：" + spec.Count + " 个条码 · " + spec.Boxes + " 箱 · " + spec.Pages + " 页。", data);
                    res.OutputFolder = outDir ?? "";
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "查看任务";
                    if (HostV2 != null && HostV2.PluginManager != null)
                    {
                        IToolTaskSession active = HostV2.PluginManager.GetMostRecentSession(_descriptor.Key);
                        if (active != null) res.TargetTaskId = active.TaskId;
                    }
                    return res;
                }));

            return tools;
        }

        private static Dictionary<string, object> DescribeJob(SerialTool.Job j, string root, string lastDir, bool valid, string err)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["valid"] = valid;
            if (!string.IsNullOrEmpty(err))
                d["error"] = err;
            d["format"] = j.Format;
            d["formatName"] = (j.Format >= 0 && j.Format < SerialTool.Job.Names.Length) ? SerialTool.Job.Names[j.Format] : "";
            d["model"] = j.Model;
            d["month"] = j.Month;
            d["color"] = j.Color;
            d["start"] = j.Start;
            d["count"] = j.Count;
            d["digits"] = j.Digits;
            d["perBox"] = j.PerBox;
            d["columns"] = j.Columns;
            d["width"] = j.Width;
            d["height"] = j.Height;
            d["fixedSheet"] = j.FixedSheet;
            d["totalW"] = j.TotalW;
            d["totalH"] = j.TotalH;
            d["cut"] = j.Cut;
            d["cutName"] = AdapterArgs.SerialCutName(j.Cut);
            d["outputRoot"] = root ?? "";
            d["lastOutputDir"] = lastDir ?? "";
            if (valid)
            {
                d["firstCode"] = j.Code(0);
                d["lastCode"] = j.Code(j.Count - 1);
                d["boxes"] = j.Boxes;
                d["pages"] = j.Pages;
                d["cols"] = j.Cols;
                d["rows"] = j.Rows;
                d["pageW"] = SerialTool.Job.F(j.PageW);
                d["pageH"] = SerialTool.Job.F(j.PageH);
                d["dieW"] = SerialTool.Job.F(j.DieW);
                d["dieH"] = SerialTool.Job.F(j.DieH);
                d["moduleMm"] = Math.Round(j.Module, 3);
                d["barHeightMm"] = Math.Round(j.BarH, 2);
            }
            return d;
        }

        private sealed class OwnedSerialBridge : ISerialBridge
        {
            private readonly SerialTool.Studio _s;
            public OwnedSerialBridge(SerialTool.Studio studio) { _s = studio; }
            public FrameworkElement GetView() { return _s.View; }
            public bool IsBusy { get { return _s.Busy; } }
            public string OutputRoot { get { return _s.OutputRoot; } set { _s.OutputRoot = value; } }
            public string LastOutputDir { get { return _s.LastOutputDir; } }
            public string LastStatus { get { return _s.LastStatus; } }
            public string LastHint { get { return _s.LastHint; } }
            public SerialTool.Job BuildSpec() { return _s.BuildSpec(); }
            public void ApplySpec(SerialTool.Job spec, bool refresh) { _s.ApplySpec(spec, refresh); }
            public void LoadDefaults(bool numeric) { _s.LoadDefaults(numeric); }
            public void RefreshPreview(int desiredPage) { _s.RefreshPreview(desiredPage); }
            public Task<string> ExportAsync(bool silentErrors, Action<int, int> onProgress, CancellationToken ct) { return _s.ExportAsync(silentErrors, onProgress, ct); }
            public void Stop() { _s.Stop(); }
        }
    }

    public sealed class ProofToolPlugin : ToolPluginBase
    {
        private readonly PluginDescriptor _descriptor;
        private IPluginHost _host;
        private IProofBridge _bridge;
        private bool _lastLoadedWasSample;

        public ProofToolPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = "proof",
                Name = "包装校验",
                Category = PluginCategory.Quality,
                Summary = "对齐 PDF 和 AI 稿，标出文字、图形和图片变化。",
                IconGeoKey = "IconGeoProof",
                EmptyIconGeoKey = "IconGeoProof",
                EmptyHintText = "选择旧版与新版 PDF / AI 稿件开始校验",
                AccentKey = "AccentProof",
                Shortcut = "Ctrl+4",
                HelpTopicId = HelpTopicIds.Proof,
                Keywords = new string[] { "校验", "比对", "对比", "包装", "ai", "pdf", "ocr", "差异", "新版", "旧版" },
                SupportedExtensions = new string[] { ".pdf", ".ai" },
                Order = 30,
                Version = "1.2.0",
                IsExternal = false,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        private static bool IsSampleToken(string value)
        {
            return string.Equals((value ?? "").Trim(), "sample", StringComparison.OrdinalIgnoreCase);
        }

        public override PluginDescriptor Descriptor { get { return _descriptor; } }

        public override void Initialize(IPluginHost host)
        {
            base.Initialize(host);
            _host = host;
            _bridge = host as IProofBridge;
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new ProofTaskSession(context);
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            return SettingsStore.GetBuiltInPluginSettingSchemas(_descriptor.Key);
        }

        public override Dictionary<string, object> GetFactoryDefaults()
        {
            return SettingsStore.GetFactoryPluginDefaults(_descriptor.Key);
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            return SettingsStore.ValidateBuiltInPluginDefaults(_descriptor.Key, candidate);
        }

        public override FrameworkElement CreateView()
        {
            if (HostV2 != null)
            {
                IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                if (s != null) return s.View;
            }
            if (_bridge != null)
                return _bridge.GetView();
            return base.CreateView();
        }

        public override bool IsBusy
        {
            get
            {
                if (base.IsBusy) return true;
                return _bridge != null && _bridge.IsBusy;
            }
        }

        public override string StatusBadgeText
        {
            get { return IsBusy ? "校验中" : ""; }
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0 || paths.Length > 2)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                if (!File.Exists(paths[i]) || !_descriptor.MatchesExtension(paths[i]))
                    return false;
            }
            return true;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;
            if (HostV2 != null)
            {
                AdapterArgs.RunOnUi(_host, delegate
                {
                    IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                    if (s != null && s.CanAcceptFiles(paths)) s.AcceptFiles(paths);
                });
                return;
            }
            if (_bridge == null) return;
            AdapterArgs.RunOnUi(_host, delegate
            {
                if (paths.Length >= 2)
                    _bridge.SetFiles(paths[0], paths[1]);
                else if (string.IsNullOrEmpty(_bridge.BeforeFile))
                    _bridge.SetFiles(paths[0], _bridge.AfterFile);
                else
                    _bridge.SetFiles(_bridge.BeforeFile, paths[0]);
                if (_host != null)
                    _host.Navigate(_descriptor.Key);
            });
        }

        public override void StopCurrentWork()
        {
            base.StopCurrentWork();
            if (_bridge != null)
                AdapterArgs.RunOnUi(_host, delegate { _bridge.Stop(); });
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new DelegateAiTool(
                "proof_set_files",
                "设置包装校验的旧版与新版 PDF/AI 文件（支持 \"sample\" 载入内置示例），并可配置 standard/fine/raw 模式、自动对齐及 PP-OCRv4。",
                "{\"type\":\"object\",\"properties\":{\"oldFile\":{\"type\":\"string\",\"description\":\"旧版 PDF/AI 路径或 sample\"},\"newFile\":{\"type\":\"string\",\"description\":\"新版 PDF/AI 路径或 sample\"},\"mode\":{\"type\":\"string\",\"description\":\"standard / fine / raw\"},\"autoAlign\":{\"type\":\"boolean\"},\"useOcr\":{\"type\":\"boolean\"},\"outputRoot\":{\"type\":\"string\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("包装校验模块未绑定到当前窗口。");

                    string oldArg = AdapterArgs.GetString(args, "oldFile", "before");
                    string newArg = AdapterArgs.GetString(args, "newFile", "after");
                    string modeArg = AdapterArgs.GetString(args, "mode");
                    string outRoot = AdapterArgs.GetString(args, "outputRoot", "outputDir");
                    bool alignVal, ocrVal;
                    bool hasAlign = AdapterArgs.TryGetBool(args, out alignVal, "autoAlign", "align");
                    bool hasOcr = AdapterArgs.TryGetBool(args, out ocrVal, "useOcr", "ocr");

                    Dictionary<string, object> data = new Dictionary<string, object>();
                    bool isSampleCall = IsSampleToken(oldArg) || IsSampleToken(newArg);
                    _lastLoadedWasSample = isSampleCall;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        if (!string.IsNullOrWhiteSpace(outRoot))
                            _bridge.OutputRoot = outRoot.Trim();
                        string nextOld = oldArg != null ? oldArg.Trim() : _bridge.BeforeFile;
                        string nextNew = newArg != null ? newArg.Trim() : _bridge.AfterFile;
                        if (oldArg != null || newArg != null)
                            _bridge.SetFiles(nextOld, nextNew);
                        if (!string.IsNullOrWhiteSpace(modeArg))
                            _bridge.CompareMode = AdapterArgs.ParseProofMode(modeArg, _bridge.CompareMode);
                        if (hasAlign)
                            _bridge.AutoAlign = alignVal;
                        if (hasOcr)
                            _bridge.UseOcr = ocrVal;

                        data["oldFile"] = _bridge.BeforeFile ?? "";
                        data["newFile"] = _bridge.AfterFile ?? "";
                        data["mode"] = AdapterArgs.ProofModeName(_bridge.CompareMode);
                        data["autoAlign"] = _bridge.AutoAlign;
                        data["useOcr"] = _bridge.UseOcr;
                    });

                    string msg = "已配置包装校验："
                        + (string.IsNullOrEmpty(Convert.ToString(data["oldFile"])) ? "未选旧版" : Path.GetFileName(Convert.ToString(data["oldFile"])))
                        + " → "
                        + (string.IsNullOrEmpty(Convert.ToString(data["newFile"])) ? "未选新版" : Path.GetFileName(Convert.ToString(data["newFile"])))
                        + "（" + data["mode"] + " · 自动对齐" + ((bool)data["autoAlign"] ? "开" : "关") + " · OCR" + ((bool)data["useOcr"] ? "开" : "关") + "）。";
                    AiToolResult res = AiToolResult.Ok(msg, data);
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "打开包装校验";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "proof_run_compare",
                "执行一次新旧包装设计稿比对（真实用户文件必须先经新旧配对核对确认后才能执行，内置 sample 示例可直接运行）。",
                "{\"type\":\"object\",\"properties\":{\"oldFile\":{\"type\":\"string\"},\"newFile\":{\"type\":\"string\"},\"mode\":{\"type\":\"string\",\"description\":\"standard / fine / raw\"},\"autoAlign\":{\"type\":\"boolean\"},\"useOcr\":{\"type\":\"boolean\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                delegate(Dictionary<string, object> args)
                {
                    string oldArg = AdapterArgs.GetString(args, "oldFile", "before");
                    string newArg = AdapterArgs.GetString(args, "newFile", "after");
                    string modeArg = AdapterArgs.GetString(args, "mode");
                    bool alignVal = true;
                    bool ocrVal = false;
                    AdapterArgs.TryGetBool(args, out alignVal, "autoAlign", "align");
                    if (!args.ContainsKey("autoAlign") && !args.ContainsKey("align"))
                        alignVal = true;
                    AdapterArgs.TryGetBool(args, out ocrVal, "useOcr", "ocr");

                    int modeIdx = AdapterArgs.ParseProofMode(modeArg, 0);
                    string modeText = AdapterArgs.ProofModeName(modeIdx);
                    AiConfirmationSpec spec = new AiConfirmationSpec
                    {
                        Title = "请核对新旧顺序",
                        Summary = modeText + " · 自动对齐" + (alignVal ? "开" : "关") + " · OCR " + (ocrVal ? "开" : "关"),
                        ConfirmLabel = "开始校验",
                        CancelLabel = "取消"
                    };
                    spec.Details["旧版"] = string.IsNullOrWhiteSpace(oldArg) ? "未选择" : Path.GetFileName(oldArg.Trim());
                    spec.Details["新版"] = string.IsNullOrWhiteSpace(newArg) ? "未选择" : Path.GetFileName(newArg.Trim());
                    spec.Details["校验条件"] = spec.Summary;
                    return spec;
                },
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null && HostV2 == null)
                        return AiToolResult.Fail("包装校验模块未绑定到当前窗口。");

                    string oldArg = AdapterArgs.GetString(args, "oldFile", "before");
                    string newArg = AdapterArgs.GetString(args, "newFile", "after");
                    string modeArg = AdapterArgs.GetString(args, "mode");
                    string boundTaskId = AdapterArgs.GetString(args, "_targetTaskId", "targetTaskId");
                    bool alignVal, ocrVal, pairingConfirmed;
                    bool hasAlign = AdapterArgs.TryGetBool(args, out alignVal, "autoAlign", "align");
                    bool hasOcr = AdapterArgs.TryGetBool(args, out ocrVal, "useOcr", "ocr");
                    bool isConfirmed = AdapterArgs.TryGetBool(args, out pairingConfirmed, "_proofPairingConfirmed") && pairingConfirmed;

                    bool explicitSample = IsSampleToken(oldArg) || IsSampleToken(newArg);
                    bool implicitSample = string.IsNullOrWhiteSpace(oldArg) && string.IsNullOrWhiteSpace(newArg) && _lastLoadedWasSample;
                    bool isSample = explicitSample || implicitSample;

                    // 7.0 Safety Gate: real user files MUST have explicit pairing confirmation before creating/expanding Proof or computing!
                    if (!isSample && !isConfirmed)
                    {
                        AiConfirmationSpec gateSpec = new AiConfirmationSpec
                        {
                            Title = "请核对新旧顺序",
                            Summary = "开始校验前请确认旧版与新版文件顺序。",
                            ConfirmLabel = "开始校验",
                            CancelLabel = "取消"
                        };
                        if (!string.IsNullOrWhiteSpace(oldArg)) gateSpec.Details["旧版"] = Path.GetFileName(oldArg.Trim());
                        if (!string.IsNullOrWhiteSpace(newArg)) gateSpec.Details["新版"] = Path.GetFileName(newArg.Trim());
                        return AiToolResult.Confirm(gateSpec, "请核对新旧顺序");
                    }

                    // Confirmed real-file run with HostV2: bind to explicit TaskId or create a new Proof task (expanding window cleanly!) and run ONCE.
                    if (!isSample && HostV2 != null)
                    {
                        string oldPath = oldArg != null ? oldArg.Trim() : "";
                        string newPath = newArg != null ? newArg.Trim() : "";
                        if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath))
                            return AiToolResult.Fail("请先选择旧版和新版 PDF / AI 文件。");
                        if (!File.Exists(oldPath))
                            return AiToolResult.Fail("旧版文件不存在，请重新选择：" + Path.GetFileName(oldPath));
                        if (!File.Exists(newPath))
                            return AiToolResult.Fail("新版文件不存在，请重新选择：" + Path.GetFileName(newPath));

                        IToolTaskSession targetSession = null;
                        if (!string.IsNullOrWhiteSpace(boundTaskId))
                        {
                            targetSession = HostV2.GetTaskSession(boundTaskId.Trim());
                            if (targetSession == null)
                                return AiToolResult.Fail("原绑定的包装校验任务已关闭，本次核对已失效。");
                        }
                        else
                        {
                            ToolPrefillPayload prefill = new ToolPrefillPayload
                            {
                                PluginKey = _descriptor.Key,
                                OpenNewTask = true,
                                AutoRunWhenValid = false
                            };
                            prefill.Parameters["oldFile"] = oldPath;
                            prefill.Parameters["newFile"] = newPath;
                            if (!string.IsNullOrWhiteSpace(modeArg)) prefill.Parameters["mode"] = modeArg.Trim();
                            if (hasAlign) prefill.Parameters["autoAlign"] = alignVal;
                            if (hasOcr) prefill.Parameters["useOcr"] = ocrVal;
                            prefill.AttachedFiles = new string[] { oldPath, newPath };

                            targetSession = AdapterArgs.RunOnUi(_host, delegate
                            {
                                return HostV2.CreateNewTask(_descriptor.Key, prefill);
                            });
                            if (targetSession == null)
                                return AiToolResult.Fail("无法创建包装校验任务窗口。");
                        }

                        if (progress != null)
                            progress("正在读取新旧包装设计稿…");

                        Dictionary<string, object> cmdArgs = new Dictionary<string, object>();
                        if (!string.IsNullOrWhiteSpace(boundTaskId))
                        {
                            cmdArgs["oldFile"] = oldPath;
                            cmdArgs["newFile"] = newPath;
                            if (!string.IsNullOrWhiteSpace(modeArg)) cmdArgs["mode"] = modeArg.Trim();
                            if (hasAlign) cmdArgs["autoAlign"] = alignVal;
                            if (hasOcr) cmdArgs["useOcr"] = ocrVal;
                        }

                        AiToolResult sessionResult = targetSession.ExecuteAiCommand("proof_run_compare", cmdArgs, progress, ct);
                        if (sessionResult == null)
                            return AiToolResult.Fail("校验未返回结果。");

                        if (sessionResult.Success && sessionResult.Data != null && sessionResult.Data.Count > 0)
                        {
                            AiToolResult enriched = BuildProofToolResult(sessionResult.Data, _descriptor.Key);
                            enriched.TargetTaskId = targetSession.TaskId;
                            enriched.NavigateLabel = "查看任务";
                            return enriched;
                        }

                        sessionResult.TargetTaskId = targetSession.TaskId;
                        sessionResult.NavigateKey = _descriptor.Key;
                        sessionResult.NavigateLabel = "查看任务";
                        return sessionResult;
                    }

                    // Sample path or headless bridge fallback
                    bool ready = false;
                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        if (oldArg != null || newArg != null)
                            _bridge.SetFiles(oldArg != null ? oldArg.Trim() : _bridge.BeforeFile, newArg != null ? newArg.Trim() : _bridge.AfterFile);
                        if (!string.IsNullOrWhiteSpace(modeArg))
                            _bridge.CompareMode = AdapterArgs.ParseProofMode(modeArg, _bridge.CompareMode);
                        if (hasAlign)
                            _bridge.AutoAlign = alignVal;
                        if (hasOcr)
                            _bridge.UseOcr = ocrVal;
                        ready = !string.IsNullOrEmpty(_bridge.BeforeFile) && !string.IsNullOrEmpty(_bridge.AfterFile);
                    });

                    if (!ready)
                        return AiToolResult.Fail("请先选择旧版和新版 PDF / AI 文件（或传入 \"sample\" 使用内置示例）。");

                    if (progress != null)
                        progress("正在读取新旧包装设计稿…");

                    Dictionary<string, object> snapshot = AdapterArgs.AwaitOnHost(
                        _host,
                        delegate { return _bridge.RunCompareAsync(progress, ct); },
                        ct);

                    AiToolResult sampleRes = BuildProofToolResult(snapshot, _descriptor.Key);
                    if (HostV2 != null && HostV2.PluginManager != null)
                    {
                        IToolTaskSession activeProof = HostV2.PluginManager.GetMostRecentSession(_descriptor.Key);
                        if (activeProof != null) sampleRes.TargetTaskId = activeProof.TaskId;
                    }
                    sampleRes.NavigateLabel = "查看任务";
                    return sampleRes;
                }));

            tools.Add(new DelegateAiTool(
                "proof_get_result",
                "读取最近一次包装校验的差异摘要、OCR 文字变化、缩略图路径和 HTML 报告路径。",
                "{\"type\":\"object\",\"properties\":{}}",
                AiToolSafety.ReadOnly,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("包装校验模块未绑定到当前窗口。");
                    Dictionary<string, object> snapshot = AdapterArgs.RunOnUi(_host, delegate { return _bridge.GetLastResultSnapshot(); });
                    if (snapshot == null)
                        return AiToolResult.Fail("当前尚无校验结果，请先运行一次包装校验。");
                    return BuildProofToolResult(snapshot, _descriptor.Key);
                }));

            tools.Add(new DelegateAiTool(
                "proof_view_result",
                "在包装校验画布中切换视图模式（diff差异 / pair并排 / old旧版 / new新版）、页码或局部聚焦某处差异编号。",
                "{\"type\":\"object\",\"properties\":{\"pageNumber\":{\"type\":\"integer\",\"description\":\"页码（从 1 开始）\"},\"viewMode\":{\"type\":\"string\",\"description\":\"diff / pair / old / new\"},\"regionIndex\":{\"type\":\"integer\",\"description\":\"差异序号（从 1 开始，0 表示返回整页）\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    if (_bridge == null)
                        return AiToolResult.Fail("包装校验模块未绑定到当前窗口。");
                    int pageNum = 1;
                    AdapterArgs.TryGetInt(args, out pageNum, "pageNumber", "page");
                    int regIdx = 0;
                    AdapterArgs.TryGetInt(args, out regIdx, "regionIndex", "region", "diffIndex");
                    string vm = AdapterArgs.GetString(args, "viewMode", "mode") ?? "diff";

                    AdapterArgs.RunOnUi(_host, delegate
                    {
                        if (HostV2 != null) HostV2.OpenOrFocusTool(_descriptor.Key);
                        _bridge.ViewResult(Math.Max(1, pageNum), vm, regIdx);
                    });

                    AiToolResult res = AiToolResult.Ok("已切换包装校验画布视图（" + vm + (regIdx > 0 ? (" · 第 " + regIdx + " 处差异") : " · 整页") + "）。");
                    res.NavigateKey = _descriptor.Key;
                    res.NavigateLabel = "查看包装校验";
                    return res;
                }));

            return tools;
        }

        private static AiToolResult BuildProofToolResult(Dictionary<string, object> snapshot, string navKey)
        {
            if (snapshot == null)
                return AiToolResult.Fail("校验未返回结果。");

            string summary = snapshot.ContainsKey("summary") ? Convert.ToString(snapshot["summary"]) : "包装校验已完成。";
            string report = snapshot.ContainsKey("reportPath") ? Convert.ToString(snapshot["reportPath"]) : "";
            string folder = snapshot.ContainsKey("folder") ? Convert.ToString(snapshot["folder"]) : "";

            StringBuilder sb = new StringBuilder();
            sb.Append(summary);
            if (snapshot.ContainsKey("ocrChanges"))
            {
                List<string> ocr = snapshot["ocrChanges"] as List<string>;
                if (ocr != null && ocr.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("OCR 识别变化：");
                    for (int i = 0; i < Math.Min(6, ocr.Count); i++)
                        sb.AppendLine(ocr[i]);
                }
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), snapshot);
            res.OutputFolder = folder;
            res.ReportPath = report;
            res.NavigateKey = navKey;
            res.NavigateLabel = "在包装校验中查看";

            if (snapshot.ContainsKey("diffThumbnails"))
            {
                List<string> thumbs = snapshot["diffThumbnails"] as List<string>;
                if (thumbs != null)
                {
                    for (int i = 0; i < Math.Min(6, thumbs.Count); i++)
                        res.PreviewPaths.Add(thumbs[i]);
                }
            }
            return res;
        }
    }

    public sealed class DielineToolPlugin : ToolPluginBase, IDielineDesignBridge
    {
        private readonly PluginDescriptor _descriptor;
        private IPluginHost _host;
        private DielineSession _headlessSession;

        public DielineToolPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = "dieline",
                Name = "包装刀线",
                Category = PluginCategory.Packaging,
                Summary = "内置 148 种包装盒型（含厂用双壁飞机盒 N15–N22、水口避位槽、实体锁槽与反压线），实时生成分层刀线并导出 DXF / SVG / PDF。",
                IconGeoKey = "IconGeoDieline",
                EmptyIconGeoKey = "IconGeoDieline",
                EmptyHintText = "从盒型库选择 148 种包装盒型或拖入 .json 参数文件",
                AccentKey = "AccentBrush",
                Shortcut = "Ctrl+5",
                HelpTopicId = HelpTopicIds.Dieline,
                Keywords = new string[]
                {
                    "包装刀线", "刀线", "刀模", "盒型", "盒型库",
                    "飞机盒", "厂用飞机盒", "双壁飞机盒", "重型飞机盒", "防撞飞机盒", "自锁飞机盒",
                    "天地盒", "双插盒", "扣底盒", "抽屉盒", "手提袋",
                    "水口", "避位槽", "锁槽", "反压线", "开窗", "开放画板", "dxf", "svg", "pdf", "json"
                },
                SupportedExtensions = new string[] { ".json" },
                Order = 40,
                Version = "1.2.0",
                IsExternal = false,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        public override PluginDescriptor Descriptor { get { return _descriptor; } }

        public override void Initialize(IPluginHost host)
        {
            base.Initialize(host);
            _host = host;
        }

        public DielineDesignSnapshot CaptureActiveDielineSnapshot(int blueprintMaxEdgePx = 1280)
        {
            return AdapterArgs.RunOnUi(_host, delegate
            {
                string err;
                DielineSession sess = ResolveSessionForAi(null, false, false, false, out err);
                if (sess == null)
                    return DielineDesignSnapshot.Empty("当前尚未打开包装刀线，请先在「包装刀线」中生成盒型，或导入 .json 刀线文件。");
                return sess.BuildDesignSnapshot(blueprintMaxEdgePx);
            });
        }

        public DielineDesignSnapshot LoadDielineFromJson(string json, int blueprintMaxEdgePx = 1280)
        {
            return DielineSession.BuildDesignSnapshotFromJson(json, blueprintMaxEdgePx);
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new DielineSession(context);
        }

        public override FrameworkElement CreateView()
        {
            if (HostV2 != null)
            {
                IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                if (s != null) return s.View;
            }
            return base.CreateView();
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            return SettingsStore.GetBuiltInPluginSettingSchemas(_descriptor.Key);
        }

        public override Dictionary<string, object> GetFactoryDefaults()
        {
            return SettingsStore.GetFactoryPluginDefaults(_descriptor.Key);
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            return SettingsStore.ValidateBuiltInPluginDefaults(_descriptor.Key, candidate);
        }

        public override string StatusBadgeText
        {
            get { return IsBusy ? "导出中" : ""; }
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p) && _descriptor.MatchesExtension(p))
                    return true;
            }
            return false;
        }

        public override void AcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return;
            if (HostV2 != null)
            {
                AdapterArgs.RunOnUi(_host, delegate
                {
                    IToolTaskSession s = HostV2.OpenOrFocusTool(_descriptor.Key);
                    if (s != null && s.CanAcceptFiles(paths))
                        s.AcceptFiles(paths);
                });
                return;
            }
            string err;
            DielineSession fallback = ResolveSessionForAi(null, true, false, false, out err);
            if (fallback != null && fallback.CanAcceptFiles(paths))
            {
                AdapterArgs.RunOnUi(_host, delegate { fallback.AcceptFiles(paths); });
            }
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            const string paramPropsJson =
                "\"box\":{\"type\":\"string\",\"description\":\"盒型编号或名称，支持 148 款盒型，含厂用飞机盒系列 N15(厂用双壁前扣飞机盒)/N16(三面双壁重型)/N17(双插耳前锁)/N18(无胶自锁)/N19(中空护边防撞)/N20(手提重型)/N21(外插耳防盗锁)/N22(易撕双胶条) 以及 HX7(下扣底/锁底盒)、HX8(自动底盒)、HX1(双插盒)、HX24(经典飞机盒)、HX39(天地盒)、HX37(书型盒)、N02(抽屉盒)、HX12(手提盒)、HX9(手提袋)、HX41(挂耳盒)、HX121(展示盒)、HX31(外箱)、N01(双封易撕电商盒)、N10(开窗飞机盒)\"},"
                + "\"boxId\":{\"type\":\"integer\",\"description\":\"数字盒型 ID，如 215(N15厂用双壁飞机盒)..222(N22)、7(HX7下扣底)、8(HX8自动底)、24(HX24)、1(HX1)、39(HX39)、37(HX37)、202(N02抽屉盒)、210(N10)\"},"
                + "\"length\":{\"type\":\"number\",\"description\":\"底面/开口面长度 L（毫米，管式锁底盒/双插盒中 L×W 为锁底和开口面且须 L≥W；例如 135×80×40 的常规立式锁底盒应传 L=80, W=40, H=135）\"},"
                + "\"width\":{\"type\":\"number\",\"description\":\"底面/开口面宽度 W（毫米，须 ≤ L；管式锁底盒一般取较窄边做底宽）\"},"
                + "\"height\":{\"type\":\"number\",\"description\":\"盒体高度 H（毫米，从底面到顶盖的垂直高度；常规立式锁底盒取最长边）\"},"
                + "\"deltaLength\":{\"type\":\"number\",\"description\":\"相对长度增减量（毫米，正数加长/负数缩短，仅 dieline_update 有效）\"},"
                + "\"deltaWidth\":{\"type\":\"number\",\"description\":\"相对宽度增减量（毫米，正数加宽/负数缩窄，仅 dieline_update 有效）\"},"
                + "\"deltaHeight\":{\"type\":\"number\",\"description\":\"相对高度增减量（毫米，正数加高/负数减矮，仅 dieline_update 有效）\"},"
                + "\"scaleFactor\":{\"type\":\"number\",\"description\":\"等比缩放系数（如 1.1 表示整体放大 10%，0.9 表示缩小 10%）\"},"
                + "\"scalePercent\":{\"type\":\"number\",\"description\":\"等比缩放百分比变化（如 10 表示放大 10%，-15 表示缩小 15%，与 scaleFactor 二选一）\"},"
                + "\"productLength\":{\"type\":\"number\",\"description\":\"内装产品实物长度（毫米；配合 clearanceMm 自动按内尺寸 basis=1 计算盒内长=产品长+2×余量）\"},"
                + "\"productWidth\":{\"type\":\"number\",\"description\":\"内装产品实物宽度（毫米）\"},"
                + "\"productHeight\":{\"type\":\"number\",\"description\":\"内装产品实物高度（毫米）\"},"
                + "\"clearanceMm\":{\"type\":\"number\",\"description\":\"每边缓冲/装配余量（毫米，默认 2 mm，易碎/泡沫内衬常用 3-10 mm）\"},"
                + "\"bottomOrientation\":{\"type\":\"string\",\"description\":\"管式/锁底盒三边朝向快捷切换：standing(小面做底/立式常规，最省纸最稳)、landscape(窄面做底/横式正视)、flat(大面做底/扁盒)\"},"
                + "\"thickness\":{\"type\":\"number\",\"description\":\"纸厚/材料厚度（毫米，0-10）\"},"
                + "\"deltaThickness\":{\"type\":\"number\",\"description\":\"相对纸厚增减量（毫米）\"},"
                + "\"boardStep\":{\"type\":\"integer\",\"description\":\"按纸材预设档位升降厚薄：+1 换厚一档，-1 换薄一档\"},"
                + "\"material\":{\"type\":\"string\",\"description\":\"纸材预设：白卡/厚卡/微瓦/350对裱/三层E瓦/E瓦/三层B瓦/灰板/五层瓦2.5/五层瓦3.0/B瓦/五层瓦3.5/五层瓦4.0/C瓦/厚瓦\"},"
                + "\"basis\":{\"type\":\"integer\",\"description\":\"尺寸基准：0压线中心 1内尺寸 2外尺寸\"},"
                + "\"enableRelief\":{\"type\":\"boolean\",\"description\":\"是否开启水口/避位清角槽（折耳/侧翼/糊口交汇避位，默认 true）\"},"
                + "\"reliefGap\":{\"type\":\"number\",\"description\":\"水口/避位槽宽度（毫米，0 为按纸厚自动计算，常用 1.5-4.0）\"},"
                + "\"deltaReliefGap\":{\"type\":\"number\",\"description\":\"相对水口宽度增减量（毫米）\"},"
                + "\"waterGap\":{\"type\":\"number\",\"description\":\"reliefGap 别名：水口宽度（毫米）\"},"
                + "\"slotWidth\":{\"type\":\"number\",\"description\":\"开槽/实体锁槽宽度（毫米，0 为按纸厚自动计算，替代零宽单切缝）\"},"
                + "\"deltaSlotWidth\":{\"type\":\"number\",\"description\":\"相对实体锁槽宽度增减量（毫米）\"},"
                + "\"enableReverseCrease\":{\"type\":\"boolean\",\"description\":\"是否开启紫色反压线图层（ReverseCrease，适合双壁回折结构）\"},"
                + "\"reverseCrease\":{\"type\":\"boolean\",\"description\":\"enableReverseCrease 别名\"},"
                + "\"topPanelPos\":{\"type\":\"integer\",\"description\":\"折叠彩盒/扣底盒顶部盖子位置：0=上一(第1面板)，1=上三(第3面板)\"},"
                + "\"bottomMainPos\":{\"type\":\"integer\",\"description\":\"扣底盒/别底盒(HX7等)底部大片位置：0=下一(第1面板放底部大片，第3面板放锁底插片)，1=下三(第3面板放底部大片，第1面板放锁底插片)\"},"
                + "\"bottomDoubleLock\":{\"type\":\"integer\",\"description\":\"扣底盒/别底盒底部双插锁扣模式：0=自动判断，1=是(强制双插)，2=否(单插)\"},"
                + "\"lockTightness\":{\"type\":\"string\",\"description\":\"锁底/插扣松紧微调：tighter(调紧：增大插脚咬合或收紧锁槽) / looser(调松)\"},"
                + "\"lockSlit\":{\"type\":\"number\",\"description\":\"锁口宽度（毫米，0 为自动计算，常用 6-12 mm）\"},"
                + "\"footW\":{\"type\":\"number\",\"description\":\"扣底盒/别底盒插脚宽度（毫米，0 为自动，须 <= W/2，仅扣底盒适用）\"},"
                + "\"footH\":{\"type\":\"number\",\"description\":\"扣底盒/别底盒插脚高度（毫米，0 为自动，仅扣底盒适用）\"},"
                + "\"foldFlap\":{\"type\":\"number\",\"description\":\"飞机盒折边/回折内侧壁高度（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"tabH\":{\"type\":\"number\",\"description\":\"飞机盒锁扣凸A/凸出高度（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"tabW\":{\"type\":\"number\",\"description\":\"飞机盒锁扣凸B/凸出宽度（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"sideEar\":{\"type\":\"number\",\"description\":\"飞机盒侧耳长度（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"lidEar\":{\"type\":\"number\",\"description\":\"飞机盒盖耳宽度（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"bevel\":{\"type\":\"number\",\"description\":\"飞机盒斜距/盖耳斜边退让（毫米，0 为自动，仅飞机盒适用）\"},"
                + "\"window\":{\"type\":\"boolean\",\"description\":\"是否开启开窗\"},"
                + "\"winW\":{\"type\":\"number\",\"description\":\"开窗宽度（毫米）\"},"
                + "\"winH\":{\"type\":\"number\",\"description\":\"开窗高度（毫米）\"},"
                + "\"deltaWinW\":{\"type\":\"number\",\"description\":\"相对开窗宽度增减量（毫米）\"},"
                + "\"deltaWinH\":{\"type\":\"number\",\"description\":\"相对开窗高度增减量（毫米）\"},"
                + "\"offsetX\":{\"type\":\"number\",\"description\":\"开窗水平偏移（毫米）\"},"
                + "\"offsetY\":{\"type\":\"number\",\"description\":\"开窗垂直偏移（毫米）\"},"
                + "\"glue\":{\"type\":\"number\",\"description\":\"糊口/糊耳宽度（毫米）\"},"
                + "\"deltaGlue\":{\"type\":\"number\",\"description\":\"相对糊口宽度增减量（毫米）\"},"
                + "\"tuck\":{\"type\":\"number\",\"description\":\"插口/插舌高度（毫米）\"},"
                + "\"deltaTuck\":{\"type\":\"number\",\"description\":\"相对插口高度增减量（毫米）\"},"
                + "\"ear\":{\"type\":\"number\",\"description\":\"耳朵/防尘翼宽度（毫米）\"},"
                + "\"radius\":{\"type\":\"number\",\"description\":\"圆角半径（毫米，0 为关闭圆角）\"},"
                + "\"finger\":{\"type\":\"number\",\"description\":\"指扣缺口尺寸（毫米，0 为关闭指扣）\"},"
                + "\"gap\":{\"type\":\"number\",\"description\":\"天地盒/抽屉盒/书型盒盖盒配合间隙（毫米；飞机盒背脊间距亦可兼容）\"},"
                + "\"lid\":{\"type\":\"number\",\"description\":\"天地盒上盖深度/高度（毫米，0 为自动，仅天地盒/多格礼盒适用）\"},"
                + "\"deltaLid\":{\"type\":\"number\",\"description\":\"相对盖深增减量（毫米）\"},"
                + "\"slot\":{\"type\":\"number\",\"description\":\"飞机盒背脊/双折间距，或纸箱/隔板槽宽（毫米）\"},"
                + "\"wrap\":{\"type\":\"number\",\"description\":\"书型盒/手提袋包边宽度（毫米）\"},"
                + "\"hole\":{\"type\":\"number\",\"description\":\"提手孔/挂孔宽度（毫米）\"},"
                + "\"lock\":{\"type\":\"number\",\"description\":\"锁口/防脱耳长度（毫米）\"},"
                + "\"rows\":{\"type\":\"integer\",\"description\":\"格挡/多格礼盒行数\"},"
                + "\"cols\":{\"type\":\"integer\",\"description\":\"格挡/多格礼盒列数\"},"
                + "\"custom\":{\"type\":\"string\",\"description\":\"自定义线段或开放画板轮廓指令\"},"
                + "\"part\":{\"type\":\"string\",\"description\":\"分件名称或 all/全部\"},"
                + "\"zoom\":{\"type\":\"number\",\"description\":\"画布缩放倍率（如 1.0 表示自适应，2.0 表示放大 200%）\"},"
                + "\"showDimensions\":{\"type\":\"boolean\",\"description\":\"是否显示总尺寸标注\"},"
                + "\"showPartLabels\":{\"type\":\"boolean\",\"description\":\"是否显示绿色结构部位标注\"},"
                + "\"keepDimensions\":{\"type\":\"boolean\",\"description\":\"切换盒型时是否保留当前长宽高与尺寸基准（dieline_update 默认为 true）\"},"
                + "\"autoFixWarnings\":{\"type\":\"boolean\",\"description\":\"参数应用后是否顺带自动修复安全可修的工艺警告（如水口/锁槽/双插）\"}";

            tools.Add(new DelegateAiTool(
                "dieline_generate",
                "打开或聚焦「包装刀线」并按盒型（支持 148 款含 N15-N22 厂用飞机盒与 HX7/HX8 扣底盒）、长宽高或产品实物尺寸+缓冲余量(productLength/Width/Height+clearanceMm)、纸厚、纸材、水口/锁槽/反压线、锁底方向及细部结构变量生成实时刀线预览，并返回有效内外尺寸、适用参数列表与结构化工艺诊断。",
                "{\"type\":\"object\",\"properties\":{" + paramPropsJson
                    + ",\"openNewTask\":{\"type\":\"boolean\",\"description\":\"是否新开独立包装刀线标签页\"}"
                    + ",\"missingFields\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}}"
                    + "}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    bool openNew = false;
                    AdapterArgs.TryGetBool(args, out openNew, "openNewTask");

                    string err;
                    DielineSession sess = ResolveSessionForAi(args, true, openNew, false, out err);
                    if (sess == null)
                        return AiToolResult.Fail(string.IsNullOrEmpty(err) ? "无法打开包装刀线任务。" : err);

                    Dictionary<string, object> normArgs = NormalizeDielineArgs(args, sess, false);
                    AiToolResult res = sess.ExecuteAiCommand("dieline_generate", normArgs, progress, ct);
                    if (res == null)
                        return AiToolResult.Fail("包装刀线生成未返回结果。");

                    EnrichDielineToolResult(sess, res, normArgs, false, false);
                    res.TargetTaskId = sess.TaskId;
                    res.NavigateKey = _descriptor.Key;
                    if (string.IsNullOrEmpty(res.NavigateLabel))
                        res.NavigateLabel = "查看包装刀线";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "dieline_update",
                "在当前已打开的「包装刀线」任务中连续修改尺寸（支持绝对值及相对增减 deltaLength/deltaWidth/deltaHeight/scaleFactor/scalePercent）、纸厚/纸材升降档(boardStep/deltaThickness)、水口/锁槽/反压线、锁底方向与松紧(lockTightness/bottomMainPos/topPanelPos/bottomDoubleLock)、飞机盒细部变量、开窗、分件、标注或缩放，同时保留其余已有配置并返回适用参数与工艺诊断。",
                "{\"type\":\"object\",\"properties\":{" + paramPropsJson + "}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string checkErr;
                    DielineSession existing = ResolveSessionForAi(args, false, false, true, out checkErr);
                    if (existing == null && !string.IsNullOrEmpty(checkErr))
                        return AiToolResult.Fail(checkErr);

                    bool initializedDefault = (existing == null);
                    string err = null;
                    DielineSession sess = existing ?? ResolveSessionForAi(args, true, false, true, out err);
                    if (sess == null)
                        return AiToolResult.Fail(string.IsNullOrEmpty(err) ? "原绑定的包装刀线任务已关闭，请重新打开后再修改。" : err);

                    if (HostV2 != null && HostV2.PluginManager != null
                        && object.ReferenceEquals(HostV2.PluginManager.GetMostRecentSession(_descriptor.Key), sess))
                    {
                        AdapterArgs.RunOnUi(_host, delegate { HostV2.OpenOrFocusTool(_descriptor.Key); });
                    }

                    Dictionary<string, object> normArgs = NormalizeDielineArgs(args, sess, true);
                    AiToolResult res = sess.ExecuteAiCommand("dieline_update", normArgs, progress, ct);
                    if (res == null)
                        return AiToolResult.Fail("包装刀线参数更新未返回结果。");

                    EnrichDielineToolResult(sess, res, normArgs, true, initializedDefault);
                    res.TargetTaskId = sess.TaskId;
                    res.NavigateKey = _descriptor.Key;
                    if (string.IsNullOrEmpty(res.NavigateLabel))
                        res.NavigateLabel = "查看包装刀线";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "dieline_inspect",
                "只读查看当前包装刀线的完整工程快照：当前盒型与画像能力、名义/有效内尺寸/压线中心/外尺寸、仅适用于当前盒型的参数清单、展开幅面与结构化工艺警告（含可自动修复项及建议值），不修改任何状态。",
                "{\"type\":\"object\",\"properties\":{\"targetTaskId\":{\"type\":\"string\",\"description\":\"可选，指定要检查的包装刀线任务 ID\"}}}",
                AiToolSafety.ReadOnly,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string err;
                    DielineSession sess = ResolveSessionForAi(args, false, false, true, out err);
                    if (sess == null)
                    {
                        if (!string.IsNullOrEmpty(err))
                            return AiToolResult.Fail(err);
                        Dictionary<string, object> emptyData = new Dictionary<string, object>();
                        emptyData["hasActiveSession"] = false;
                        return AiToolResult.Ok("当前尚未打开包装刀线任务，可先调用 dieline_recommend 推荐盒型，或调用 dieline_generate 生成预览。", emptyData);
                    }

                    AiToolResult res = sess.ExecuteAiCommand("dieline_inspect", args, progress, ct);
                    if (res == null)
                    {
                        Dictionary<string, object> snap = AdapterArgs.RunOnUi(_host, delegate { return sess.BuildLiveUiSnapshot(); });
                        string summary = AdapterArgs.RunOnUi(_host, delegate { return sess.BuildLiveUiSummary(); });
                        res = AiToolResult.Ok(summary, snap);
                    }
                    if (res.Data == null)
                        res.Data = new Dictionary<string, object>();
                    res.Data["hasActiveSession"] = true;
                    EnrichDielineToolResult(sess, res, null, false, false);
                    res.TargetTaskId = sess.TaskId;
                    res.NavigateKey = _descriptor.Key;
                    if (string.IsNullOrEmpty(res.NavigateLabel))
                        res.NavigateLabel = "查看包装刀线";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "dieline_recommend",
                "按产品类型、重量/承重等级、三维尺寸、使用场景、功能需求（开窗/手提/挂货架/免胶/双壁/易撕退货/精品礼盒）与用户排除约束，从 148 款盒型中智能推荐并排序，返回每款的结构优缺点、匹配理由、推荐纸材与朝向建议（只读，不切换当前画布）。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"query\":{\"type\":\"string\",\"description\":\"自然语言包装需求，如：装一把机械键盘防撞快递发货、装2kg五金配件不要双插\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"内装产品名称，如：精华液、机械键盘、五金配件、口红、香水\"},"
                    + "\"scenario\":{\"type\":\"string\",\"description\":\"使用场景，如：电商快递发货、超市挂货架、高端送礼、台面展示、电商易撕退货\"},"
                    + "\"loadLevel\":{\"type\":\"string\",\"description\":\"承重等级：light(轻载<0.5kg) / medium(常规0.5-1.5kg) / heavy(较重1.5-3kg) / extra_heavy(重型>3kg)，亦兼容数字 1-4\"},"
                    + "\"length\":{\"type\":\"number\",\"description\":\"参考长度（毫米，可选）\"},"
                    + "\"width\":{\"type\":\"number\",\"description\":\"参考宽度（毫米，可选）\"},"
                    + "\"height\":{\"type\":\"number\",\"description\":\"参考高度（毫米，可选）\"},"
                    + "\"requireWindow\":{\"type\":\"boolean\",\"description\":\"是否需要开窗展示\"},"
                    + "\"requireHandle\":{\"type\":\"boolean\",\"description\":\"是否需要手提/提手\"},"
                    + "\"requireHanger\":{\"type\":\"boolean\",\"description\":\"是否需要挂孔/挂耳上架\"},"
                    + "\"requireGlueFree\":{\"type\":\"boolean\",\"description\":\"是否需要免胶带/无胶自锁\"},"
                    + "\"requireDoubleWall\":{\"type\":\"boolean\",\"description\":\"是否需要双壁抗压/护边防撞\"},"
                    + "\"requireTearStrip\":{\"type\":\"boolean\",\"description\":\"是否需要易撕拉链/退货双胶条\"},"
                    + "\"preferRigidGift\":{\"type\":\"boolean\",\"description\":\"是否偏向硬盒/礼盒/天地盖/书型盒\"},"
                    + "\"excludedKeywords\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"排除的盒型或结构关键词，如 [\\\"双插\\\",\\\"飞机盒\\\"]\"},"
                    + "\"limit\":{\"type\":\"integer\",\"description\":\"返回候选数量上限（默认 5，最大 15）\"}"
                    + "}}",
                AiToolSafety.ReadOnly,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    return BuildDirectBoxRecommendResult(args);
                }));

            tools.Add(new DelegateAiTool(
                "dieline_autofix",
                "根据当前包装刀线的工艺诊断报告（DielineCheck），自动修复可安全修正的工艺警告（水口避位、实体锁槽宽度、双壁折边间距、宽锁底双插、开窗安全边距、可选纸厚升级与扁管朝向优化），并返回修复前后对比与剩余警告。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"includeMaterial\":{\"type\":\"boolean\",\"description\":\"存在薄卡大盒或材质不匹配警告时是否允许自动加厚纸材（默认 false，传 true 开启）\"},"
                    + "\"includeOrientation\":{\"type\":\"boolean\",\"description\":\"存在扁管锁底朝向警告时是否允许自动切换为小面立式（默认 false，避免违背用户显式尺寸）\"},"
                    + "\"allowMaterialUpgrade\":{\"type\":\"boolean\",\"description\":\"includeMaterial 别名\"},"
                    + "\"allowOrientationFix\":{\"type\":\"boolean\",\"description\":\"includeOrientation 别名\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string err;
                    DielineSession sess = ResolveSessionForAi(args, false, false, true, out err);
                    if (sess == null)
                        return AiToolResult.Fail(string.IsNullOrEmpty(err) ? "当前尚无打开的包装刀线可修复，请先生成或打开一个盒型。" : err);

                    Dictionary<string, object> fwdArgs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    if (args != null)
                    {
                        foreach (KeyValuePair<string, object> kv in args)
                            fwdArgs[kv.Key] = kv.Value;
                    }
                    bool flagVal;
                    if (!fwdArgs.ContainsKey("includeMaterial") && AdapterArgs.TryGetBool(args, out flagVal, "allowMaterialUpgrade", "fixMaterial"))
                        fwdArgs["includeMaterial"] = flagVal;
                    if (!fwdArgs.ContainsKey("includeOrientation") && AdapterArgs.TryGetBool(args, out flagVal, "allowOrientationFix", "fixOrientation"))
                        fwdArgs["includeOrientation"] = flagVal;

                    AiToolResult res = sess.ExecuteAiCommand("dieline_autofix", fwdArgs, progress, ct);
                    if (res == null)
                    {
                        res = ExecuteAdapterAutoFixFallback(sess, fwdArgs, progress, ct);
                    }
                    EnrichDielineToolResult(sess, res, fwdArgs, true, false);
                    res.TargetTaskId = sess.TaskId;
                    res.NavigateKey = _descriptor.Key;
                    if (string.IsNullOrEmpty(res.NavigateLabel))
                        res.NavigateLabel = "查看包装刀线";
                    return res;
                }));

            tools.Add(new DelegateAiTool(
                "dieline_search_boxes",
                "按关键词、分类或盒型编号检索全部 148 种包装盒型（含厂用飞机盒系列 N15-N22），返回结构特性说明与匹配结果；openLibrary=true 时在「包装刀线」中打开盒型库展示，AI 仅调研选型时建议传 openLibrary=false。",
                "{\"type\":\"object\",\"properties\":{\"query\":{\"type\":\"string\",\"description\":\"检索关键词，如 厂用飞机盒、飞机盒、双壁飞机盒、天地盒、双插盒、N15、HX24\"},\"category\":{\"type\":\"string\",\"description\":\"可选分类名\"},\"openLibrary\":{\"type\":\"boolean\",\"description\":\"是否打开包装刀线盒型库并应用筛选（默认 true；仅查询选型时可设 false）\"},\"limit\":{\"type\":\"integer\",\"description\":\"返回条数上限（默认 30）\"}}}",
                AiToolSafety.AutoRun,
                _descriptor.Key,
                null,
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    bool openLib = true;
                    bool parsedOpen;
                    if (AdapterArgs.TryGetBool(args, out parsedOpen, "openLibrary"))
                        openLib = parsedOpen;

                    if (openLib)
                    {
                        string err;
                        DielineSession sess = ResolveSessionForAi(args, true, false, false, out err);
                        if (sess != null)
                        {
                            AiToolResult res = sess.ExecuteAiCommand("dieline_search_boxes", args, progress, ct);
                            if (res != null)
                            {
                                res.TargetTaskId = sess.TaskId;
                                res.NavigateKey = _descriptor.Key;
                                if (string.IsNullOrEmpty(res.NavigateLabel))
                                    res.NavigateLabel = "打开盒型库";
                                return res;
                            }
                        }
                    }

                    return BuildDirectBoxSearchResult(args);
                }));

            tools.Add(new DelegateAiTool(
                "dieline_export",
                "将当前包装刀线导出为 DXF / SVG / 专色 PDF、核尺寸图及工单说明至统一输出目录（写入文件，默认需用户确认）。",
                "{\"type\":\"object\",\"properties\":{\"format\":{\"type\":\"string\",\"description\":\"导出格式：dxf / svg / pdf / all / workorder / checksvg（默认 all）\"},\"outputRoot\":{\"type\":\"string\",\"description\":\"可选覆盖输出根目录\"}}}",
                AiToolSafety.ConfirmBeforeWrite,
                _descriptor.Key,
                delegate(Dictionary<string, object> args)
                {
                    string err;
                    DielineSession sess = ResolveSessionForAi(args, false, false, false, out err);
                    if (sess != null)
                    {
                        return AdapterArgs.RunOnUi(_host, delegate
                        {
                            AiConfirmationSpec conf = sess.BuildExportConfirmation(args);
                            if (conf != null && sess.CheckReport != null && sess.CheckReport.HasWarnings && !conf.Details.ContainsKey("工艺提醒"))
                            {
                                conf.Details["工艺提醒"] = "当前存在 " + sess.CheckReport.WarningCount + " 项工艺提醒，建议确认或先执行自动修复";
                            }
                            return conf;
                        });
                    }

                    string fmt = AdapterArgs.GetString(args, "format", "exportFormat") ?? "all";
                    string outOverride = AdapterArgs.GetString(args, "outputRoot", "outputDir");
                    string baseOut = !string.IsNullOrWhiteSpace(outOverride)
                        ? outOverride.Trim()
                        : (_host != null ? (_host.OutputRoot ?? "") : "");
                    string dest = string.IsNullOrWhiteSpace(baseOut) ? "包装刀线" : Path.Combine(baseOut, "包装刀线");

                    AiConfirmationSpec fallback = new AiConfirmationSpec
                    {
                        Title = "确认导出包装刀线",
                        Summary = "将导出当前包装刀线（格式：" + fmt + "）",
                        ConfirmLabel = "导出刀线",
                        CancelLabel = "取消"
                    };
                    fallback.Details["格式"] = fmt;
                    fallback.Details["输出目录"] = dest;
                    fallback.Details["打样说明"] = DielineCatalog.SamplingDisclaimer;
                    return fallback;
                },
                delegate(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
                {
                    string err;
                    DielineSession sess = ResolveSessionForAi(args, true, false, true, out err);
                    if (sess == null)
                        return AiToolResult.Fail(string.IsNullOrEmpty(err) ? "原绑定的包装刀线任务已关闭，本次导出已失效。" : err);

                    if (progress != null)
                        progress("正在导出包装刀线文件…");

                    AiToolResult res = sess.ExecuteAiCommand("dieline_export", args, progress, ct);
                    if (res == null)
                        return AiToolResult.Fail("包装刀线导出未返回结果。");

                    res.TargetTaskId = sess.TaskId;
                    res.NavigateKey = _descriptor.Key;
                    if (string.IsNullOrEmpty(res.NavigateLabel))
                        res.NavigateLabel = "查看包装刀线";
                    return res;
                }));

            return tools;
        }

        private Dictionary<string, object> NormalizeDielineArgs(Dictionary<string, object> rawArgs, DielineSession sess, bool isUpdate)
        {
            Dictionary<string, object> norm = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (rawArgs != null)
            {
                foreach (KeyValuePair<string, object> kv in rawArgs)
                    norm[kv.Key] = kv.Value;
            }

            // Normalize string-with-unit numeric parameters (e.g. "20cm" -> 200.0, "20公分" -> 200.0)
            string[] mmKeys = new string[]
            {
                "length", "width", "height", "thickness", "board",
                "deltaLength", "deltaWidth", "deltaHeight", "deltaThickness",
                "productLength", "productWidth", "productHeight", "clearanceMm",
                "reliefGap", "waterGap", "deltaReliefGap", "slotWidth", "deltaSlotWidth",
                "glue", "deltaGlue", "tuck", "deltaTuck", "lid", "deltaLid",
                "winW", "winH", "deltaWinW", "deltaWinH", "offsetX", "offsetY",
                "ear", "radius", "finger", "gap", "slot", "wrap", "hole", "lock",
                "lockSlit", "footW", "footH", "foldFlap", "tabH", "tabW", "sideEar", "lidEar", "bevel"
            };
            for (int i = 0; i < mmKeys.Length; i++)
            {
                string key = mmKeys[i];
                if (norm.ContainsKey(key) && norm[key] is string)
                {
                    double parsedMm;
                    if (AdapterArgs.TryGetMmDouble(norm, out parsedMm, key))
                        norm[key] = parsedMm;
                }
            }

            // Prevent double-scaling if both scaleFactor and scalePercent were provided
            if (norm.ContainsKey("scaleFactor") && norm.ContainsKey("scalePercent"))
            {
                norm.Remove("scalePercent");
            }

            return norm;
        }

        private void EnrichDielineToolResult(
            DielineSession sess,
            AiToolResult res,
            Dictionary<string, object> passedArgs,
            bool isUpdate,
            bool initializedDefaultSession)
        {
            if (sess == null || res == null)
                return;
            if (res.Data == null)
                res.Data = new Dictionary<string, object>();

            AdapterArgs.RunOnUi(_host, delegate
            {
                DielineDesign design = sess.Design;
                DielineSpec spec = sess.Spec;
                DielineCheckReport report = sess.CheckReport;

                if (isUpdate)
                    res.Data["initializedDefaultSession"] = initializedDefaultSession;

                // Ensure canonical inner/centerline/outer effective dimensions are always present
                if (spec != null && !res.Data.ContainsKey("effectiveInnerL"))
                {
                    double iL, iW, iH, cL, cW, cH, oL, oW, oH;
                    spec.ComputeDimensionEnvelope(out iL, out iW, out iH, out cL, out cW, out cH, out oL, out oW, out oH);
                    res.Data["effectiveInnerL"] = Math.Round(iL, 2);
                    res.Data["effectiveInnerW"] = Math.Round(iW, 2);
                    res.Data["effectiveInnerH"] = Math.Round(iH, 2);
                    res.Data["effectiveCenterL"] = Math.Round(cL, 2);
                    res.Data["effectiveCenterW"] = Math.Round(cW, 2);
                    res.Data["effectiveCenterH"] = Math.Round(cH, 2);
                    res.Data["effectiveOuterL"] = Math.Round(oL, 2);
                    res.Data["effectiveOuterW"] = Math.Round(oW, 2);
                    res.Data["effectiveOuterH"] = Math.Round(oH, 2);
                }

                // Ensure canonical applicableParams list is always present
                if (design != null && !res.Data.ContainsKey("applicableParams"))
                {
                    List<string> appKeys = new List<string>();
                    IEnumerable<string> rawKeys = design.GetApplicableParamKeys();
                    if (rawKeys != null)
                    {
                        foreach (string k in rawKeys)
                        {
                            if (!string.IsNullOrWhiteSpace(k))
                                appKeys.Add(k);
                        }
                    }
                    res.Data["applicableParams"] = appKeys;
                }

                // Ensure canonical structuredWarnings and autoFixableCount are always present
                if (report != null)
                {
                    if (!res.Data.ContainsKey("structuredWarnings"))
                    {
                        res.Data["structuredWarnings"] = report.ToIssueDictionaries();
                    }
                    if (!res.Data.ContainsKey("autoFixableCount"))
                    {
                        IList<DielineIssue> fixable = report.GetAutoFixableIssues();
                        res.Data["autoFixableCount"] = fixable != null ? fixable.Count : 0;
                    }
                }

                // Build recovery guidance when validation failed
                if (!res.Success && design != null && spec != null)
                {
                    Dictionary<string, object> validRanges = new Dictionary<string, object>();
                    List<string> hints = new List<string>();
                    double minDim = design.SupportsHeight
                        ? Math.Min(spec.L, Math.Min(spec.W, spec.H))
                        : Math.Min(spec.L, spec.W);
                    double maxBoard = Math.Max(0.2, Math.Round(minDim / 3.0 - 0.1, 2));
                    validRanges["minDimensionMm"] = 10.0;
                    validRanges["maxBoardForCurrentSizeMm"] = maxBoard;
                    if (spec.Board * 3.0 >= minDim)
                        hints.Add("当前纸厚(" + DielineNet.FormatMm(spec.Board) + "mm)对尺寸偏厚，建议纸厚 < " + DielineNet.FormatMm(maxBoard) + " mm 或增大最小边尺寸");

                    if (design.Family == DielineStyleId.LidBase)
                    {
                        validRanges["lidRangeMm"] = "5 ~ " + DielineNet.FormatMm(spec.H) + " (或 0 自动)";
                        if (spec.Lid > spec.H || (spec.Lid > 0 && spec.Lid < 5))
                            hints.Add("盖深需在 5~" + DielineNet.FormatMm(spec.H) + " mm 之间，或设为 0 自动计算");
                    }
                    if (design.SupportsWindow && (spec.WinW > 0 || spec.WinH > 0))
                    {
                        double faceH = (design.Family == DielineStyleId.Mailer || design.Family == DielineStyleId.MailerLock || design.Family == DielineStyleId.Return || design.Family == DielineStyleId.LidBase || design.Family == DielineStyleId.Tray || design.Family == DielineStyleId.Book || design.Family == DielineStyleId.Drawer)
                            ? spec.W
                            : (design.SupportsHeight ? spec.H : spec.W);
                        double maxWinW = Math.Max(0, Math.Round(spec.L - 16.0, 1));
                        double maxWinH = Math.Max(0, Math.Round(faceH - 16.0, 1));
                        validRanges["maxSafeWindowMm"] = DielineNet.FormatMm(maxWinW) + " × " + DielineNet.FormatMm(maxWinH);
                        hints.Add("建议开窗尺寸不超过 " + DielineNet.FormatMm(maxWinW) + "×" + DielineNet.FormatMm(maxWinH) + " mm 并保持居中");
                    }
                    if (design.IsSnapLockBottom)
                    {
                        validRanges["maxFootWMm"] = Math.Round(spec.W * 0.5, 1);
                    }
                    res.Data["validRanges"] = validRanges;
                    res.Data["recoveryHints"] = hints;
                    if (hints.Count > 0 && (res.Message ?? "").IndexOf("建议", StringComparison.Ordinal) < 0)
                    {
                        res.Message = (res.Message ?? "") + "（排查建议：" + string.Join("；", hints.ToArray()) + "）";
                    }
                    return;
                }

                // Success message enrichment: make default-init, ignored params, adapted params, and craft warnings visible to BOTH AI and offline users
                StringBuilder extra = new StringBuilder();
                string baseMsg = res.Message ?? "";

                if (initializedDefaultSession && baseMsg.IndexOf("默认盒型", StringComparison.Ordinal) < 0)
                {
                    extra.Append("（注：当前无活动刀线任务，已初始化默认盒型并应用本次修改）");
                }

                List<string> ignoredDetails = ReadStringListFromData(res.Data, "ignoredParamDetails");
                if (ignoredDetails.Count == 0)
                    ignoredDetails = ReadStringListFromData(res.Data, "ignoredParams");
                if (ignoredDetails.Count > 0 && baseMsg.IndexOf("忽略", StringComparison.Ordinal) < 0 && baseMsg.IndexOf("不适用", StringComparison.Ordinal) < 0)
                {
                    extra.Append(" 已忽略不适用于当前盒型的参数：").Append(string.Join("、", ignoredDetails.ToArray())).Append("。");
                }

                List<string> adapted = ReadStringListFromData(res.Data, "adaptedParams");
                if (adapted.Count > 0
                    && baseMsg.IndexOf("自动适配", StringComparison.Ordinal) < 0
                    && baseMsg.IndexOf("联动调整", StringComparison.Ordinal) < 0)
                {
                    extra.Append(" 已自动适配关联参数：").Append(string.Join("、", adapted.ToArray())).Append("。");
                }

                if (report != null && report.HasWarnings && baseMsg.IndexOf("工艺提醒", StringComparison.Ordinal) < 0)
                {
                    List<string> warnTexts = new List<string>();
                    for (int i = 0; i < report.Issues.Count; i++)
                    {
                        DielineIssue iss = report.Issues[i];
                        if (iss != null && iss.Severity == DielineIssueSeverity.Warning && !string.IsNullOrWhiteSpace(iss.Message))
                        {
                            warnTexts.Add(iss.Message);
                            if (warnTexts.Count >= 2) break;
                        }
                    }
                    if (warnTexts.Count > 0)
                    {
                        extra.Append(" 工艺提醒（").Append(report.WarningCount).Append(" 项）：");
                        extra.Append(string.Join("；", warnTexts.ToArray()));
                        if (report.WarningCount > warnTexts.Count)
                            extra.Append(" 等。");
                        else
                            extra.Append("。");
                        int fixCount = 0;
                        object fcObj;
                        if (res.Data.TryGetValue("autoFixableCount", out fcObj) && fcObj != null)
                            int.TryParse(Convert.ToString(fcObj, CultureInfo.InvariantCulture), out fixCount);
                        if (fixCount > 0)
                            extra.Append("（其中 ").Append(fixCount).Append(" 项支持一键自动修复）");
                    }
                }

                if (extra.Length > 0)
                {
                    res.Message = baseMsg + extra.ToString();
                }
            });
        }

        private static List<string> ReadStringListFromData(Dictionary<string, object> data, string key)
        {
            List<string> result = new List<string>();
            if (data == null || !data.ContainsKey(key) || data[key] == null)
                return result;
            IEnumerable en = data[key] as IEnumerable;
            if (en != null && !(data[key] is string))
            {
                foreach (object item in en)
                {
                    if (item == null) continue;
                    string s = Convert.ToString(item, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(s))
                        result.Add(s.Trim());
                }
            }
            return result;
        }

        private AiToolResult ExecuteAdapterAutoFixFallback(
            DielineSession sess,
            Dictionary<string, object> args,
            Action<string> progress,
            CancellationToken ct)
        {
            bool allowMat = false;
            bool parsedMat;
            if (AdapterArgs.TryGetBool(args, out parsedMat, "includeMaterial", "allowMaterialUpgrade", "fixMaterial"))
                allowMat = parsedMat;

            bool allowOrient = false;
            bool parsedOrient;
            if (AdapterArgs.TryGetBool(args, out parsedOrient, "includeOrientation", "allowOrientationFix", "fixOrientation"))
                allowOrient = parsedOrient;

            Dictionary<string, object> fixArgs = AdapterArgs.RunOnUi(_host, delegate
            {
                return sess.CheckReport != null
                    ? sess.CheckReport.BuildAutoFixArgs(allowMat, allowOrient)
                    : new Dictionary<string, object>();
            });
            if (fixArgs == null || fixArgs.Count == 0)
            {
                Dictionary<string, object> snap = AdapterArgs.RunOnUi(_host, delegate { return sess.BuildLiveUiSnapshot(); });
                return AiToolResult.Ok("当前包装刀线未发现需要自动修复的工艺警告。", snap);
            }

            AiToolResult updated = sess.ExecuteAiCommand("dieline_update", fixArgs, progress, ct);
            if (updated == null)
                return AiToolResult.Fail("自动修复未返回结果。");
            if (updated.Data == null)
                updated.Data = new Dictionary<string, object>();
            updated.Data["appliedFixes"] = fixArgs;
            return updated;
        }

        private AiToolResult BuildDirectBoxRecommendResult(Dictionary<string, object> args)
        {
            DielineRecommendationQuery q = new DielineRecommendationQuery();
            q.Query = (AdapterArgs.GetString(args, "query", "keyword", "requirement") ?? "").Trim();
            q.ProductName = (AdapterArgs.GetString(args, "productName", "product") ?? "").Trim();
            q.Scenario = (AdapterArgs.GetString(args, "scenario", "usage") ?? "").Trim();

            string rawLoad = (AdapterArgs.GetString(args, "loadLevel", "loadRating", "weight", "load") ?? "").Trim();
            int loadNum;
            if (int.TryParse(rawLoad, NumberStyles.Integer, CultureInfo.InvariantCulture, out loadNum))
            {
                if (loadNum >= 4) q.LoadLevel = "extra_heavy";
                else if (loadNum == 3) q.LoadLevel = "heavy";
                else if (loadNum == 2) q.LoadLevel = "medium";
                else if (loadNum == 1) q.LoadLevel = "light";
            }
            else if (!string.IsNullOrEmpty(rawLoad))
            {
                q.LoadLevel = rawLoad;
            }

            double dv;
            if (AdapterArgs.TryGetMmDouble(args, out dv, "length", "l", "productLength") && dv > 0) q.LengthMm = dv;
            if (AdapterArgs.TryGetMmDouble(args, out dv, "width", "w", "productWidth") && dv > 0) q.WidthMm = dv;
            if (AdapterArgs.TryGetMmDouble(args, out dv, "height", "h", "productHeight") && dv > 0) q.HeightMm = dv;

            bool bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireWindow", "window")) q.RequireWindow = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireHandle", "handle")) q.RequireHandle = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireHanger", "hanger")) q.RequireHanger = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireGlueFree", "glueFree")) q.RequireGlueFree = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireDoubleWall", "doubleWall")) q.RequireDoubleWall = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "requireTearStrip", "tearStrip")) q.RequireTearStrip = bv;
            if (AdapterArgs.TryGetBool(args, out bv, "preferRigidGift", "rigidGift")) q.PreferRigidGift = bv;

            string[] excluded = AdapterArgs.GetStringArray(args, "excludedKeywords", "avoidBoxTypes", "exclude");
            if (excluded.Length > 0)
            {
                if (q.ExcludedKeywords == null)
                    q.ExcludedKeywords = new List<string>();
                for (int i = 0; i < excluded.Length; i++)
                    q.ExcludedKeywords.Add(excluded[i]);
            }

            int limit = 5;
            int parsedLimit;
            if (AdapterArgs.TryGetInt(args, out parsedLimit, "limit") && parsedLimit > 0)
                limit = Math.Min(15, parsedLimit);
            q.Limit = limit;

            List<DielineRecommendation> recs = DielineCatalog.Recommend(q);
            List<object> items = new List<object>();
            StringBuilder sb = new StringBuilder();
            if (recs == null || recs.Count == 0)
            {
                sb.Append("未找到完全满足所有排除条件的盒型，请适当放宽筛选条件。");
            }
            else
            {
                sb.AppendLine("根据你的包装需求，推荐以下 " + recs.Count + " 款盒型（按匹配度排序）：");
                for (int i = 0; i < recs.Count; i++)
                {
                    DielineRecommendation rec = recs[i];
                    if (rec == null || rec.Design == null) continue;
                    Dictionary<string, object> row = rec.ToDictionary();
                    items.Add(row);

                    List<string> reasons = new List<string>();
                    if (rec.MatchedReasons != null)
                    {
                        foreach (string r in rec.MatchedReasons)
                        {
                            if (!string.IsNullOrWhiteSpace(r))
                                reasons.Add(r.Trim());
                            if (reasons.Count >= 3) break;
                        }
                    }

                    sb.Append(i + 1).Append(". **").Append(rec.Design.Code).Append(" ").Append(rec.Design.Name).Append("**（").Append(rec.Design.Group).Append("）");
                    if (!string.IsNullOrEmpty(rec.RecommendedMaterial))
                        sb.Append(" · 推荐 ").Append(rec.RecommendedMaterial).Append(" ").Append(DielineNet.FormatMm(rec.RecommendedBoardMm)).Append("mm");
                    if (reasons.Count > 0)
                        sb.Append(" — ").Append(string.Join("；", reasons.ToArray()));
                    sb.AppendLine();
                }
            }

            Dictionary<string, object> data = new Dictionary<string, object>();
            data["query"] = q.Query;
            data["count"] = items.Count;
            data["recommendations"] = items;
            if (items.Count > 0)
            {
                data["topMatch"] = items[0];
                if (recs != null && recs.Count > 0 && recs[0].Design != null)
                {
                    data["topBoxCode"] = recs[0].Design.Code;
                    data["topBoxId"] = recs[0].Design.Id;
                    data["topBoxName"] = recs[0].Design.Name;
                }
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), data);
            res.NavigateKey = _descriptor.Key;
            res.NavigateLabel = "打开包装刀线";
            return res;
        }

        private DielineSession ResolveSessionForAi(
            Dictionary<string, object> args,
            bool createIfMissing,
            bool preferNewTask,
            bool requireBoundIfSpecified,
            out string error)
        {
            error = null;
            string boundTaskId = AdapterArgs.GetString(args, "_targetTaskId", "targetTaskId");
            if (!string.IsNullOrWhiteSpace(boundTaskId))
            {
                string trimmedId = boundTaskId.Trim();
                if (HostV2 != null)
                {
                    DielineSession bound = HostV2.GetTaskSession(trimmedId) as DielineSession;
                    if (bound != null)
                        return bound;
                    if (requireBoundIfSpecified)
                    {
                        error = "原绑定的包装刀线任务已关闭，本次操作已失效。";
                        return null;
                    }
                }
                else if (_headlessSession != null
                    && string.Equals(_headlessSession.TaskId, trimmedId, StringComparison.OrdinalIgnoreCase))
                {
                    return _headlessSession;
                }
            }

            if (HostV2 != null)
            {
                if (preferNewTask)
                {
                    return AdapterArgs.RunOnUi(_host, delegate
                    {
                        return HostV2.CreateNewTask(_descriptor.Key, null) as DielineSession;
                    });
                }

                if (!createIfMissing)
                {
                    DielineSession active = HostV2.ActiveSession as DielineSession;
                    if (active != null)
                        return active;
                    if (HostV2.PluginManager != null)
                        return HostV2.PluginManager.GetMostRecentSession(_descriptor.Key) as DielineSession;
                    return null;
                }

                return AdapterArgs.RunOnUi(_host, delegate
                {
                    return HostV2.OpenOrFocusTool(_descriptor.Key) as DielineSession;
                });
            }

            if (_headlessSession == null && createIfMissing)
            {
                _headlessSession = AdapterArgs.RunOnUi(_host, delegate
                {
                    SettingsStore st = _host != null ? (_host.GetSettings() as SettingsStore) : null;
                    string outRoot = _host != null ? _host.OutputRoot : null;
                    return new DielineSession(_host, st, outRoot);
                });
            }
            return _headlessSession;
        }

        private AiToolResult BuildDirectBoxSearchResult(Dictionary<string, object> args)
        {
            string query = (AdapterArgs.GetString(args, "query", "keyword", "box") ?? "").Trim();
            string category = (AdapterArgs.GetString(args, "category", "group") ?? "").Trim();
            int limit = 30;
            int parsedLimit;
            if (AdapterArgs.TryGetInt(args, out parsedLimit, "limit") && parsedLimit > 0)
                limit = Math.Min(DielineCatalog.Count, parsedLimit);

            List<DielineDesign> matches = DielineCatalog.Search(query, string.IsNullOrEmpty(category) ? null : category);
            List<object> items = new List<object>();
            StringBuilder sb = new StringBuilder();
            int showCount = Math.Min(matches.Count, limit);
            sb.Append("共找到 " + matches.Count + " 款匹配盒型");
            if (!string.IsNullOrEmpty(query))
                sb.Append("（关键词：「" + query + "」）");
            sb.Append("：");

            for (int i = 0; i < showCount; i++)
            {
                DielineDesign d = matches[i];
                Dictionary<string, object> row = new Dictionary<string, object>();
                row["id"] = d.Id;
                row["code"] = d.Code;
                row["name"] = d.Name;
                row["group"] = d.Group;
                row["family"] = d.Family.ToString();
                row["hintText"] = d.HintText ?? "";
                row["supportsHeight"] = d.SupportsHeight;
                row["supportsWindow"] = d.SupportsWindow;
                row["isLockBottom"] = d.IsLockBottomBox;
                row["isFactoryMailer"] = d.IsFactoryMailer;
                DielineBoxProfile prof = DielineCatalog.GetProfile(d.Id);
                if (prof != null)
                {
                    row["pros"] = prof.Pros ?? "";
                    row["cons"] = prof.Cons ?? "";
                    row["materialClass"] = prof.MaterialClass ?? "";
                    row["loadRating"] = prof.LoadRating;
                    row["defaultBoardMm"] = prof.DefaultBoardMm;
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
            data["matches"] = items;

            AiToolResult res = AiToolResult.Ok(sb.ToString(), data);
            res.NavigateKey = _descriptor.Key;
            res.NavigateLabel = "打开盒型库";
            return res;
        }
    }
}
