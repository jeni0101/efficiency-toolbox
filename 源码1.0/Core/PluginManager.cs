using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Toolbox.Core
{
    public sealed class PluginManager
    {
        private readonly object _sync = new object();
        private readonly List<IToolPlugin> _plugins = new List<IToolPlugin>();
        private readonly List<PluginLoadReport> _reports = new List<PluginLoadReport>();
        private readonly Dictionary<string, IToolPlugin> _byKey = new Dictionary<string, IToolPlugin>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IAiTool> _toolsByName = new Dictionary<string, IAiTool>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IAiTool> _tools = new List<IAiTool>();
        private readonly Dictionary<string, string> _shortcutOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Multi-instance task session tracking
        private readonly Dictionary<string, IToolTaskSession> _sessionsById = new Dictionary<string, IToolTaskSession>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IToolTaskSession> _sessionOrder = new List<IToolTaskSession>();
        private readonly Dictionary<string, string> _lastActiveTaskByPlugin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _slotCounterByPlugin = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private string _externalDir;

        public event Action<IToolTaskSession> SessionCreated;
        public event Action<IToolTaskSession> SessionClosed;

        private static readonly HashSet<string> HostReservedShortcuts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "F1",
            "CTRL+K",
            "CTRL+B",
            "CTRL+1",
            "CTRL+2",
            "CTRL+3",
            "CTRL+4",
            "CTRL+5",
            "CTRL+T",
            "CTRL+W",
            "CTRL+\\",
            "CTRL+,",
            "CTRL+Z",
            "CTRL+Y",
            "ESC",
            "ESCAPE"
        };

        private static readonly HashSet<string> BuiltInReservedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "home",
            "ai",
            "help",
            "settings"
        };

        public static bool IsHostReservedShortcut(string shortcut)
        {
            string norm = NormalizeShortcut(shortcut);
            return !string.IsNullOrEmpty(norm) && HostReservedShortcuts.Contains(norm);
        }

        public static string ResolveEffectiveIconGeoKey(PluginDescriptor desc)
        {
            if (desc == null || string.IsNullOrWhiteSpace(desc.IconGeoKey))
                return "IconGeoExt";
            return desc.IconGeoKey.Trim();
        }

        public PluginManager()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
            _externalDir = Path.Combine(baseDir, "Plugins");
        }

        public string ExternalPluginDirectory
        {
            get { return _externalDir; }
            set { _externalDir = value ?? ""; }
        }

        public IList<IToolPlugin> Plugins
        {
            get
            {
                lock (_sync)
                {
                    return new List<IToolPlugin>(_plugins).AsReadOnly();
                }
            }
        }

        public IList<PluginLoadReport> LoadReports
        {
            get
            {
                lock (_sync)
                {
                    return new List<PluginLoadReport>(_reports).AsReadOnly();
                }
            }
        }

        public IList<IToolTaskSession> ActiveSessions
        {
            get
            {
                lock (_sync)
                {
                    return new List<IToolTaskSession>(_sessionOrder).AsReadOnly();
                }
            }
        }

        public bool IsAnyBusy
        {
            get
            {
                List<IToolPlugin> pluginSnapshot;
                List<IToolTaskSession> sessionSnapshot;
                lock (_sync)
                {
                    pluginSnapshot = new List<IToolPlugin>(_plugins);
                    sessionSnapshot = new List<IToolTaskSession>(_sessionOrder);
                }
                for (int i = 0; i < sessionSnapshot.Count; i++)
                {
                    try
                    {
                        if (sessionSnapshot[i].IsBusy)
                            return true;
                    }
                    catch
                    {
                    }
                }
                for (int i = 0; i < pluginSnapshot.Count; i++)
                {
                    try
                    {
                        if (pluginSnapshot[i].IsBusy)
                            return true;
                    }
                    catch
                    {
                    }
                }
                return false;
            }
        }

        public void DiscoverAndInitialize(IPluginHost host)
        {
            CloseAllSessions();
            lock (_sync)
            {
                _plugins.Clear();
                _reports.Clear();
                _byKey.Clear();
                _toolsByName.Clear();
                _tools.Clear();
                _shortcutOwners.Clear();
                _slotCounterByPlugin.Clear();
            }

            DiscoverBuiltIn(host);
            DiscoverExternalDirectory(_externalDir, host);
        }

        public int DiscoverBuiltIn(IPluginHost host)
        {
            Assembly self = typeof(PluginManager).Assembly;
            int loaded = DiscoverAssembly(self, host, "内置模块", false);
            RebuildIndexes();
            return loaded;
        }

        public int DiscoverExternalDirectory(string dir, IPluginHost host)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return 0;

            Batch.EnsureHostAssemblyResolver();

            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories);
            }
            catch (Exception ex)
            {
                AddReport(dir, "", "", true, false, "扫描扩展目录失败: " + ex.Message, "");
                return 0;
            }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            int loaded = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string dllPath = files[i];
                Assembly asm;
                try
                {
                    asm = Assembly.LoadFrom(dllPath);
                }
                catch (Exception ex)
                {
                    AddReport(dllPath, Path.GetFileName(dllPath), "", true, false, "程序集加载失败: " + ex.Message, "");
                    continue;
                }

                loaded += DiscoverAssembly(asm, host, dllPath, true);
            }

            RebuildIndexes();
            return loaded;
        }

        public int DiscoverAssembly(Assembly assembly, IPluginHost host, string source, bool isExternal)
        {
            if (assembly == null)
                return 0;

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                types = rtle.Types ?? new Type[0];
                if (isExternal)
                {
                    string loaderErr = BuildLoaderExceptionMessage(rtle);
                    AddReport(source, Path.GetFileName(source), "", true, false, loaderErr, "");
                }
            }
            catch (Exception ex)
            {
                if (isExternal)
                    AddReport(source, Path.GetFileName(source), "", true, false, "读取类型失败: " + ex.Message, "");
                return 0;
            }

            Type contractType = typeof(IToolPlugin);
            int count = 0;

            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t == null || t.IsAbstract || t.IsInterface || !contractType.IsAssignableFrom(t))
                    continue;

                ConstructorInfo ctor = t.GetConstructor(Type.EmptyTypes);
                if (ctor == null)
                {
                    AddReport(source, t.FullName, "", isExternal, false, "缺少公共无参构造函数", "");
                    continue;
                }

                IToolPlugin plugin;
                try
                {
                    plugin = (IToolPlugin)Activator.CreateInstance(t);
                }
                catch (Exception ex)
                {
                    AddReport(source, t.FullName, "", isExternal, false, "实例化失败: " + UnwrapMessage(ex), "");
                    continue;
                }

                if (RegisterPluginInternal(plugin, host, source, isExternal))
                    count++;
            }

            RebuildIndexes();
            return count;
        }

        public bool RegisterPlugin(IToolPlugin plugin, IPluginHost host, string source, bool isExternal)
        {
            bool ok = RegisterPluginInternal(plugin, host, source, isExternal);
            RebuildIndexes();
            return ok;
        }

        private bool RegisterPluginInternal(IToolPlugin plugin, IPluginHost host, string source, bool isExternal)
        {
            if (plugin == null)
                return false;

            PluginDescriptor desc;
            try
            {
                desc = plugin.Descriptor;
            }
            catch (Exception ex)
            {
                AddReport(source, plugin.GetType().FullName, "", isExternal, false, "读取插件描述失败: " + UnwrapMessage(ex), "");
                return false;
            }

            if (desc == null || string.IsNullOrWhiteSpace(desc.Key))
            {
                AddReport(source, plugin.GetType().FullName, "", isExternal, false, "插件 Descriptor 或 Key 为空", "");
                return false;
            }

            if (isExternal)
            {
                desc.IsExternal = true;
                if (string.IsNullOrEmpty(desc.Category))
                    desc.Category = PluginCategory.External;
                if (BuiltInReservedKeys.Contains(desc.Key.Trim()))
                {
                    AddReport(source, desc.Name, desc.Key, true, false, "外部插件不能占用宿主保留路由标识: " + desc.Key, "");
                    return false;
                }
            }

            if (string.IsNullOrWhiteSpace(desc.IconGeoKey))
                desc.IconGeoKey = "IconGeoExt";

            if (plugin is IToolPluginV2 && !desc.SupportsMultiInstance)
                desc.SupportsMultiInstance = true;

            lock (_sync)
            {
                if (_byKey.ContainsKey(desc.Key))
                {
                    AddReportLocked(source, desc.Name, desc.Key, isExternal, false, "插件标识重复: " + desc.Key, "");
                    return false;
                }
            }

            try
            {
                plugin.Initialize(host);
            }
            catch (Exception ex)
            {
                AddReport(source, desc.Name, desc.Key, isExternal, false, "初始化失败: " + UnwrapMessage(ex), "");
                return false;
            }

            List<IAiTool> pluginTools = new List<IAiTool>();
            try
            {
                IEnumerable<IAiTool> rawTools = plugin.GetAiTools();
                if (rawTools != null)
                {
                    foreach (IAiTool tool in rawTools)
                    {
                        if (tool != null && !string.IsNullOrWhiteSpace(tool.Name))
                            pluginTools.Add(tool);
                    }
                }
            }
            catch (Exception ex)
            {
                AddReport(source, desc.Name, desc.Key, isExternal, false, "读取 AI 工具失败: " + UnwrapMessage(ex), "");
                return false;
            }

            string warning = "";
            lock (_sync)
            {
                if (_byKey.ContainsKey(desc.Key))
                {
                    AddReportLocked(source, desc.Name, desc.Key, isExternal, false, "插件标识重复: " + desc.Key, "");
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(desc.Shortcut))
                {
                    string sc = NormalizeShortcut(desc.Shortcut);
                    string existingOwner;
                    if (isExternal && HostReservedShortcuts.Contains(sc))
                    {
                        warning = "快捷键冲突（" + desc.Shortcut + " 为宿主保留快捷键，已忽略外部插件绑定）";
                        desc.Shortcut = "";
                    }
                    else if (_shortcutOwners.TryGetValue(sc, out existingOwner))
                    {
                        warning = "快捷键冲突（" + desc.Shortcut + " 已被 " + existingOwner + " 占用，已忽略冲突绑定）";
                        if (isExternal)
                            desc.Shortcut = "";
                    }
                    else
                    {
                        _shortcutOwners[sc] = desc.Key;
                    }
                }

                _plugins.Add(plugin);
                _byKey[desc.Key] = plugin;
                for (int i = 0; i < pluginTools.Count; i++)
                {
                    IAiTool tool = pluginTools[i];
                    if (!_toolsByName.ContainsKey(tool.Name))
                    {
                        _toolsByName[tool.Name] = tool;
                        _tools.Add(tool);
                    }
                    else if (isExternal)
                    {
                        string toolWarn = "AI 工具名冲突（" + tool.Name + " 已注册，已跳过重复工具）";
                        warning = string.IsNullOrEmpty(warning) ? toolWarn : (warning + "；" + toolWarn);
                    }
                }
                AddReportLocked(source, desc.Name, desc.Key, isExternal, true, "", warning);
            }

            return true;
        }

        // ---------------- Multi-Instance Task Sessions ----------------

        public IToolTaskSession CreateTaskSession(
            string pluginKey,
            IPluginHost host,
            SettingsStore settings,
            string outputRoot,
            ToolPrefillPayload prefill = null)
        {
            IToolPlugin plugin = Get(pluginKey);
            if (plugin == null)
                throw new InvalidOperationException("未找到插件：" + pluginKey);

            Dictionary<string, object> defaultsSnapshot = settings != null
                ? settings.GetPluginDefaults(plugin.Descriptor.Key)
                : GetPluginFactoryDefaults(plugin.Descriptor.Key);

            string slotLabel = AllocateSlotLabel(plugin.Descriptor.Key);
            ToolTaskContext context = new ToolTaskContext(
                plugin.Descriptor.Key,
                host,
                settings,
                outputRoot,
                defaultsSnapshot,
                prefill,
                null,
                plugin.Descriptor.Name,
                slotLabel);

            return CreateTaskSession(plugin.Descriptor.Key, context);
        }

        public IToolTaskSession CreateTaskSession(string pluginKey, ToolTaskContext context)
        {
            IToolPlugin plugin = Get(pluginKey);
            if (plugin == null)
                throw new InvalidOperationException("未找到插件：" + pluginKey);
            if (context == null)
                throw new ArgumentNullException("context");

            IToolTaskSession session;
            try
            {
                IToolPluginV2 v2 = plugin as IToolPluginV2;
                if (v2 != null)
                {
                    session = v2.CreateTaskSession(context);
                }
                else
                {
                    session = new LegacyPluginTaskSession(plugin, context);
                }
            }
            catch (Exception ex)
            {
                string msg = "插件 " + (plugin.Descriptor != null && !string.IsNullOrWhiteSpace(plugin.Descriptor.Name) ? plugin.Descriptor.Name : pluginKey) + " 创建任务视图失败: " + UnwrapMessage(ex);
                AddReport(pluginKey, plugin.Descriptor != null ? plugin.Descriptor.Name : pluginKey, pluginKey, plugin.Descriptor != null && plugin.Descriptor.IsExternal, false, msg, "");
                throw new InvalidOperationException(msg, ex);
            }

            if (session == null)
                throw new InvalidOperationException("插件 " + pluginKey + " 未返回有效的任务会话。");

            RegisterSession(session);
            return session;
        }

        public void RegisterSession(IToolTaskSession session)
        {
            if (session == null || string.IsNullOrWhiteSpace(session.TaskId))
                return;

            lock (_sync)
            {
                if (!_sessionsById.ContainsKey(session.TaskId))
                    _sessionOrder.Add(session);
                _sessionsById[session.TaskId] = session;
                if (!string.IsNullOrWhiteSpace(session.PluginKey))
                    _lastActiveTaskByPlugin[session.PluginKey] = session.TaskId;
            }

            Action<IToolTaskSession> created = SessionCreated;
            if (created != null)
            {
                try { created(session); }
                catch { }
            }
        }

        public IToolTaskSession GetSession(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;
            lock (_sync)
            {
                IToolTaskSession found;
                return _sessionsById.TryGetValue(taskId, out found) ? found : null;
            }
        }

        public IList<IToolTaskSession> GetSessionsByPlugin(string pluginKey)
        {
            List<IToolTaskSession> result = new List<IToolTaskSession>();
            if (string.IsNullOrWhiteSpace(pluginKey))
                return result;
            lock (_sync)
            {
                for (int i = 0; i < _sessionOrder.Count; i++)
                {
                    IToolTaskSession s = _sessionOrder[i];
                    if (s != null && string.Equals(s.PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase))
                        result.Add(s);
                }
            }
            return result;
        }

        public IToolTaskSession GetMostRecentSession(string pluginKey)
        {
            if (string.IsNullOrWhiteSpace(pluginKey))
                return null;
            lock (_sync)
            {
                string lastId;
                IToolTaskSession found;
                if (_lastActiveTaskByPlugin.TryGetValue(pluginKey, out lastId)
                    && !string.IsNullOrEmpty(lastId)
                    && _sessionsById.TryGetValue(lastId, out found))
                {
                    return found;
                }
                for (int i = _sessionOrder.Count - 1; i >= 0; i--)
                {
                    IToolTaskSession s = _sessionOrder[i];
                    if (s != null && string.Equals(s.PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase))
                        return s;
                }
                return null;
            }
        }

        public void MarkSessionActivated(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return;
            lock (_sync)
            {
                IToolTaskSession s;
                if (_sessionsById.TryGetValue(taskId, out s) && s != null && !string.IsNullOrWhiteSpace(s.PluginKey))
                    _lastActiveTaskByPlugin[s.PluginKey] = s.TaskId;
            }
        }

        public bool CloseSession(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return false;

            IToolTaskSession removed = null;
            lock (_sync)
            {
                if (_sessionsById.TryGetValue(taskId, out removed))
                {
                    _sessionsById.Remove(taskId);
                    _sessionOrder.Remove(removed);

                    string pKey = removed != null ? removed.PluginKey : null;
                    if (!string.IsNullOrWhiteSpace(pKey))
                    {
                        string tracked;
                        if (_lastActiveTaskByPlugin.TryGetValue(pKey, out tracked)
                            && string.Equals(tracked, taskId, StringComparison.OrdinalIgnoreCase))
                        {
                            _lastActiveTaskByPlugin.Remove(pKey);
                            for (int i = _sessionOrder.Count - 1; i >= 0; i--)
                            {
                                if (string.Equals(_sessionOrder[i].PluginKey, pKey, StringComparison.OrdinalIgnoreCase))
                                {
                                    _lastActiveTaskByPlugin[pKey] = _sessionOrder[i].TaskId;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            if (removed == null)
                return false;

            try { removed.Dispose(); }
            catch { }

            Action<IToolTaskSession> closed = SessionClosed;
            if (closed != null)
            {
                try { closed(removed); }
                catch { }
            }
            return true;
        }

        public void CloseAllSessions()
        {
            List<IToolTaskSession> snapshot;
            lock (_sync)
            {
                snapshot = new List<IToolTaskSession>(_sessionOrder);
                _sessionsById.Clear();
                _sessionOrder.Clear();
                _lastActiveTaskByPlugin.Clear();
            }
            for (int i = 0; i < snapshot.Count; i++)
            {
                try { snapshot[i].Dispose(); }
                catch { }
            }
        }

        private string AllocateSlotLabel(string pluginKey)
        {
            int nextIndex;
            lock (_sync)
            {
                int current;
                if (!_slotCounterByPlugin.TryGetValue(pluginKey, out current))
                    current = 0;
                nextIndex = current;
                _slotCounterByPlugin[pluginKey] = current + 1;
            }
            int letterIdx = nextIndex % 26;
            int cycle = nextIndex / 26;
            char ch = (char)('A' + letterIdx);
            return cycle == 0 ? ch.ToString() : (ch.ToString() + (cycle + 1).ToString());
        }

        // ---------------- Plugin Settings & Help Introspection ----------------

        public IList<PluginSettingSchema> GetPluginSettingSchemas(string pluginKey)
        {
            IToolPlugin plugin = Get(pluginKey);
            IToolPluginV2 v2 = plugin as IToolPluginV2;
            if (v2 != null)
            {
                try
                {
                    IList<PluginSettingSchema> custom = v2.GetSettingSchemas();
                    if (custom != null && custom.Count > 0)
                        return custom;
                }
                catch
                {
                }
            }
            return SettingsStore.GetBuiltInPluginSettingSchemas(pluginKey);
        }

        public Dictionary<string, object> GetPluginFactoryDefaults(string pluginKey)
        {
            IToolPlugin plugin = Get(pluginKey);
            IToolPluginV2 v2 = plugin as IToolPluginV2;
            if (v2 != null)
            {
                try
                {
                    Dictionary<string, object> custom = v2.GetFactoryDefaults();
                    if (custom != null && custom.Count > 0)
                        return OutputPathGuard.CloneDictionary(custom);
                }
                catch
                {
                }
            }
            return SettingsStore.GetFactoryPluginDefaults(pluginKey);
        }

        public SettingsValidationResult ValidatePluginDefaults(string pluginKey, Dictionary<string, object> candidate)
        {
            SettingsValidationResult res = SettingsStore.ValidateBuiltInPluginDefaults(pluginKey, candidate);
            IToolPlugin plugin = Get(pluginKey);
            IToolPluginV2 v2 = plugin as IToolPluginV2;
            if (v2 != null)
            {
                try
                {
                    SettingsValidationResult custom = v2.ValidateDefaults(candidate);
                    res.Merge(custom);
                }
                catch (Exception ex)
                {
                    res.AddError("plugin", "插件默认值校验异常: " + ex.Message);
                }
            }
            return res;
        }

        public IList<PluginHelpTopicRegistration> GetAllPluginHelpTopics()
        {
            List<PluginHelpTopicRegistration> result = new List<PluginHelpTopicRegistration>();
            IList<IToolPlugin> snapshot = Plugins;
            for (int i = 0; i < snapshot.Count; i++)
            {
                IToolPluginV2 v2 = snapshot[i] as IToolPluginV2;
                if (v2 == null)
                    continue;
                try
                {
                    IList<PluginHelpTopicRegistration> topics = v2.GetHelpTopics();
                    if (topics != null)
                    {
                        for (int j = 0; j < topics.Count; j++)
                        {
                            if (topics[j] != null && !string.IsNullOrWhiteSpace(topics[j].TopicId))
                                result.Add(topics[j]);
                        }
                    }
                }
                catch
                {
                }
            }
            return result;
        }

        private void RebuildIndexes()
        {
            lock (_sync)
            {
                _plugins.Sort(ComparePlugins);
                _byKey.Clear();
                for (int i = 0; i < _plugins.Count; i++)
                {
                    IToolPlugin p = _plugins[i];
                    PluginDescriptor d = p.Descriptor;
                    if (d != null && !string.IsNullOrWhiteSpace(d.Key) && !_byKey.ContainsKey(d.Key))
                        _byKey[d.Key] = p;
                }
            }
        }

        private static int ComparePlugins(IToolPlugin a, IToolPlugin b)
        {
            PluginDescriptor da = a != null ? a.Descriptor : null;
            PluginDescriptor db = b != null ? b.Descriptor : null;
            int catA = PluginCategory.SortOrder(da != null ? da.Category : PluginCategory.External);
            int catB = PluginCategory.SortOrder(db != null ? db.Category : PluginCategory.External);
            int cmp = catA.CompareTo(catB);
            if (cmp != 0)
                return cmp;
            int orderA = da != null ? da.Order : 999;
            int orderB = db != null ? db.Order : 999;
            cmp = orderA.CompareTo(orderB);
            if (cmp != 0)
                return cmp;
            string nameA = da != null ? (da.Name ?? "") : "";
            string nameB = db != null ? (db.Name ?? "") : "";
            return string.Compare(nameA, nameB, StringComparison.OrdinalIgnoreCase);
        }

        public IToolPlugin Get(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            lock (_sync)
            {
                IToolPlugin found;
                if (_byKey.TryGetValue(key, out found))
                    return found;
                return null;
            }
        }

        public IList<IAiTool> GetAllAiTools()
        {
            lock (_sync)
            {
                return new List<IAiTool>(_tools).AsReadOnly();
            }
        }

        public IAiTool FindTool(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            lock (_sync)
            {
                IAiTool found;
                if (_toolsByName.TryGetValue(name, out found))
                    return found;
                return null;
            }
        }

        public IList<IToolPlugin> FindMatchingFilePlugins(string[] paths)
        {
            List<IToolPlugin> result = new List<IToolPlugin>();
            if (paths == null || paths.Length == 0)
                return result;

            List<IToolPlugin> snapshot;
            lock (_sync)
            {
                snapshot = new List<IToolPlugin>(_plugins);
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                IToolPlugin p = snapshot[i];
                try
                {
                    if (p.CanAcceptFiles(paths))
                        result.Add(p);
                }
                catch
                {
                }
            }
            return result;
        }

        public void StopAll()
        {
            List<IToolPlugin> pluginSnapshot;
            List<IToolTaskSession> sessionSnapshot;
            lock (_sync)
            {
                pluginSnapshot = new List<IToolPlugin>(_plugins);
                sessionSnapshot = new List<IToolTaskSession>(_sessionOrder);
            }
            for (int i = 0; i < sessionSnapshot.Count; i++)
            {
                try
                {
                    sessionSnapshot[i].CancelWork();
                }
                catch
                {
                }
            }
            for (int i = 0; i < pluginSnapshot.Count; i++)
            {
                try
                {
                    pluginSnapshot[i].StopCurrentWork();
                }
                catch
                {
                }
            }
        }

        private static string NormalizeShortcut(string shortcut)
        {
            if (string.IsNullOrWhiteSpace(shortcut))
                return "";
            string s = shortcut.Trim().ToUpperInvariant().Replace(" ", "");
            s = s.Replace("CONTROL+", "CTRL+");
            s = s.Replace("OEM5", "\\");
            s = s.Replace("OEMCOMMA", ",");
            return s;
        }

        private void AddReport(string source, string name, string key, bool isExternal, bool loaded, string error, string warning)
        {
            lock (_sync)
            {
                AddReportLocked(source, name, key, isExternal, loaded, error, warning);
            }
        }

        private void AddReportLocked(string source, string name, string key, bool isExternal, bool loaded, string error, string warning)
        {
            PluginLoadReport report = new PluginLoadReport();
            report.Source = source ?? "";
            report.PluginName = name ?? "";
            report.Key = key ?? "";
            report.IsExternal = isExternal;
            report.Loaded = loaded;
            report.Error = error ?? "";
            report.Warning = warning ?? "";
            _reports.Add(report);
        }

        private static string UnwrapMessage(Exception ex)
        {
            if (ex == null)
                return "";
            if (ex is TargetInvocationException && ex.InnerException != null)
                return ex.InnerException.Message;
            return ex.Message;
        }

        private static string BuildLoaderExceptionMessage(ReflectionTypeLoadException rtle)
        {
            if (rtle == null)
                return "加载类型失败";
            if (rtle.LoaderExceptions != null && rtle.LoaderExceptions.Length > 0)
            {
                for (int i = 0; i < rtle.LoaderExceptions.Length; i++)
                {
                    if (rtle.LoaderExceptions[i] != null)
                        return "部分类型加载失败: " + rtle.LoaderExceptions[i].Message;
                }
            }
            return rtle.Message;
        }
    }
}
