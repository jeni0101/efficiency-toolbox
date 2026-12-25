using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Toolbox.Core;

namespace Toolbox.AI
{
    public sealed class AiOrchestrator
    {
        private readonly object _sync = new object();
        private readonly PluginManager _pluginManager;
        private readonly SettingsStore _settings;
        private readonly OpenAiClient _openAiClient;
        private readonly OfflineIntentRouter _offlineRouter;
        private readonly AiPathAliasMap _aliasMap = new AiPathAliasMap();

        private readonly List<IAiTool> _extraTools = new List<IAiTool>();
        private readonly List<AiChatEntry> _entries = new List<AiChatEntry>();
        private readonly Dictionary<string, AiChatEntry> _entriesById = new Dictionary<string, AiChatEntry>();
        private readonly Dictionary<string, AiPendingConfirmation> _pendingById = new Dictionary<string, AiPendingConfirmation>();
        private readonly List<Dictionary<string, object>> _conversationHistory = new List<Dictionary<string, object>>();

        private bool _isBusy;
        private AiEngineSource _lastEngine = AiEngineSource.Offline;
        private string _lastPrivacyDisclosure = "";

        // Turn-local staged proof pairing for online tool calls (proof_set_files -> proof_run_compare)
        private string _stagedProofOldFile = "";
        private string _stagedProofNewFile = "";
        private string _stagedProofMode = "standard";
        private bool? _stagedProofAutoAlign;
        private bool? _stagedProofUseOcr;

        public event Action<AiTurnUpdate> Updated;

        // Optional UI host callbacks for immutable TaskId verification & Live Workspace Vision (null-safe in headless tests)
        public Func<string, string> ResolveActiveTaskId { get; set; }
        public Func<string, bool> IsTaskOpen { get; set; }
        public Func<string, IToolTaskSession> ResolveTaskSession { get; set; }
        public Func<string> CaptureLiveWorkspaceContext { get; set; }

        public const int MaxHistoryTurnsToSend = 20;

        public AiPathAliasMap PathAliases
        {
            get { return _aliasMap; }
        }

        public string LastPrivacyDisclosure
        {
            get
            {
                lock (_sync) { return _lastPrivacyDisclosure; }
            }
        }

        public IList<AiChatEntry> Entries
        {
            get
            {
                lock (_sync)
                {
                    return new List<AiChatEntry>(_entries);
                }
            }
        }

        public bool IsBusy
        {
            get
            {
                lock (_sync)
                {
                    return _isBusy;
                }
            }
        }

        public AiEngineSource LastEngine
        {
            get
            {
                lock (_sync)
                {
                    return _lastEngine;
                }
            }
        }

        public IList<AiPendingConfirmation> PendingConfirmations
        {
            get
            {
                lock (_sync)
                {
                    List<AiPendingConfirmation> list = new List<AiPendingConfirmation>();
                    foreach (AiPendingConfirmation p in _pendingById.Values)
                    {
                        if (p.Status == AiConfirmationStatus.Pending)
                            list.Add(p);
                    }
                    return list;
                }
            }
        }

        public AiOrchestrator(PluginManager pluginManager, SettingsStore settings)
            : this(pluginManager, settings, null, null)
        {
        }

        public AiOrchestrator(
            PluginManager pluginManager,
            SettingsStore settings,
            IList<IAiTool> extraTools,
            OpenAiClient openAiClient)
        {
            _pluginManager = pluginManager;
            _settings = settings ?? new SettingsStore();
            int maxRounds = Math.Max(OpenAiClient.DefaultMaxToolRounds, _settings.AiMaxToolRounds);
            _openAiClient = openAiClient ?? new OpenAiClient(null, _settings.AiTimeoutSeconds, maxRounds);
            _offlineRouter = new OfflineIntentRouter();

            if (extraTools != null)
            {
                SetExtraTools(extraTools);
            }
        }

        public void SetExtraTools(IList<IAiTool> extraTools)
        {
            lock (_sync)
            {
                _extraTools.Clear();
                if (extraTools != null)
                {
                    for (int i = 0; i < extraTools.Count; i++)
                    {
                        if (extraTools[i] != null)
                            _extraTools.Add(extraTools[i]);
                    }
                }
            }
        }

        public IList<IAiTool> GetAllAvailableTools()
        {
            List<IAiTool> combined = new List<IAiTool>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            lock (_sync)
            {
                for (int i = 0; i < _extraTools.Count; i++)
                {
                    IAiTool t = _extraTools[i];
                    if (t != null && !string.IsNullOrWhiteSpace(t.Name) && seen.Add(t.Name))
                        combined.Add(t);
                }
            }

            if (_pluginManager != null)
            {
                IList<IAiTool> pluginTools = _pluginManager.GetAllAiTools();
                if (pluginTools != null)
                {
                    for (int i = 0; i < pluginTools.Count; i++)
                    {
                        IAiTool t = pluginTools[i];
                        if (t != null && !string.IsNullOrWhiteSpace(t.Name) && seen.Add(t.Name))
                            combined.Add(t);
                    }
                }
            }

            return combined;
        }

        public IAiTool FindTool(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            lock (_sync)
            {
                for (int i = 0; i < _extraTools.Count; i++)
                {
                    IAiTool t = _extraTools[i];
                    if (t != null && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
                        return t;
                }
            }

            if (_pluginManager != null)
                return _pluginManager.FindTool(name);

            return null;
        }

        public AiRoutePlan PreviewOfflineRoute(string text, IList<string> attachmentPaths)
        {
            string trimmed = (text ?? "").Trim();
            List<AiAttachment> attachments = BuildAttachments(attachmentPaths);
            Dictionary<string, object> dielineCtx = TryCaptureActiveDielineData();
            AiRoutePlan plan = _offlineRouter.Route(trimmed, attachments, dielineCtx);

            // When Online AI is enabled, never let offline Help/Navigate/Prefill hijack advisory,
            // comparative, or nuanced packaging engineering queries that need LLM reasoning.
            if (plan != null && ShouldUseOnline())
            {
                if (plan.NeedsOnlineReasoning || plan.IsAdvisoryQuery)
                {
                    plan.Matched = false;
                    plan.ActionKind = AiRouteActionKind.Chat;
                    plan.HelpTopicId = "";
                    plan.OpenTaskTabDirectly = false;
                    plan.Steps.Clear();
                }
                else if (plan.ActionKind == AiRouteActionKind.Help
                    && string.Equals(plan.HelpTopicId, "dieline", StringComparison.OrdinalIgnoreCase)
                    && !IsExplicitHelpUiCommand(trimmed))
                {
                    plan.Matched = false;
                    plan.ActionKind = AiRouteActionKind.Chat;
                    plan.HelpTopicId = "";
                    plan.OpenTaskTabDirectly = false;
                    plan.Steps.Clear();
                }
            }

            return plan;
        }

        private static bool IsExplicitHelpUiCommand(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string lower = text.Trim().ToLowerInvariant();
            if (lower == "帮助" || lower == "help" || lower == "快捷键")
                return true;
            return lower.Contains("帮助中心")
                || lower.Contains("打开帮助")
                || lower.Contains("查看帮助")
                || lower.Contains("使用说明")
                || lower.Contains("教程")
                || lower.Contains("快捷键")
                || lower.Contains("f1");
        }

        private Dictionary<string, object> TryCaptureActiveDielineData()
        {
            string activeId = ResolveActiveDielineTaskId();
            if (string.IsNullOrWhiteSpace(activeId) || ResolveTaskSession == null)
                return null;
            try
            {
                IToolTaskSession sess = ResolveTaskSession(activeId);
                if (sess == null)
                    return null;
                TaskStateSnapshot snap = sess.GetSnapshot();
                if (snap == null || snap.CustomData == null || snap.CustomData.Count == 0)
                    return null;
                return snap.CustomData;
            }
            catch
            {
                return null;
            }
        }

        private static string BuildActiveDielineEngineeringContext(Dictionary<string, object> data, bool supplementOnly)
        {
            if (data == null || data.Count == 0)
                return "";

            StringBuilder sb = new StringBuilder();
            string code = GetArgString(data, "boxCode");
            string name = GetArgString(data, "boxName");
            if (!supplementOnly)
            {
                sb.Append("【当前包装刀线状态】");
                if (!string.IsNullOrEmpty(code) || !string.IsNullOrEmpty(name))
                    sb.Append(code ?? "").Append(" ").Append(name ?? "");
                string l = GetArgString(data, "length");
                string w = GetArgString(data, "width");
                string h = GetArgString(data, "height");
                if (!string.IsNullOrEmpty(l) && !string.IsNullOrEmpty(w))
                {
                    sb.Append(" · 名义尺寸 ").Append(l).Append("×").Append(w);
                    if (!string.IsNullOrEmpty(h)) sb.Append("×").Append(h);
                    sb.Append(" mm");
                }
                string thick = GetArgString(data, "thickness", "board");
                string mat = GetArgString(data, "material");
                if (!string.IsNullOrEmpty(thick))
                {
                    sb.Append(" · 纸厚 ").Append(thick).Append("mm");
                    if (!string.IsNullOrEmpty(mat)) sb.Append("(").Append(mat).Append(")");
                }
            }
            else
            {
                sb.Append("【当前包装刀线工程详情】");
            }

            int basisVal;
            object basisObj;
            if (data.TryGetValue("basis", out basisObj) && basisObj != null && OutputPathGuard.TryConvertInt(basisObj, out basisVal))
            {
                string basisName = basisVal == 1 ? "内尺寸" : (basisVal == 2 ? "外尺寸" : "压线中心");
                sb.Append(" 尺寸基准=").Append(basisName);
            }

            string inL = GetArgString(data, "effectiveInnerL");
            string inW = GetArgString(data, "effectiveInnerW");
            string inH = GetArgString(data, "effectiveInnerH");
            if (!string.IsNullOrEmpty(inL) && !string.IsNullOrEmpty(inW))
            {
                sb.Append(" · 有效内尺寸 ").Append(inL).Append("×").Append(inW);
                if (!string.IsNullOrEmpty(inH)) sb.Append("×").Append(inH);
                sb.Append("mm");
            }

            string outL = GetArgString(data, "effectiveOuterL");
            string outW = GetArgString(data, "effectiveOuterW");
            string outH = GetArgString(data, "effectiveOuterH");
            if (!string.IsNullOrEmpty(outL) && !string.IsNullOrEmpty(outW))
            {
                sb.Append(" · 有效外尺寸 ").Append(outL).Append("×").Append(outW);
                if (!string.IsNullOrEmpty(outH)) sb.Append("×").Append(outH);
                sb.Append("mm");
            }

            string sw = GetArgString(data, "sheetW");
            string sh = GetArgString(data, "sheetH");
            if (!string.IsNullOrEmpty(sw) && !string.IsNullOrEmpty(sh))
            {
                sb.Append(" · 展开 ").Append(sw).Append("×").Append(sh).Append("mm");
            }

            List<string> applicable = ExtractStringListFromObj(data, "applicableParams", 24);
            if (applicable.Count > 0)
            {
                sb.AppendLine();
                sb.Append("适用参数：").Append(string.Join(", ", applicable.ToArray()));
            }

            List<string> structuredWarnLines = ExtractStructuredWarningSummaries(data, 6);
            if (structuredWarnLines.Count > 0)
            {
                sb.AppendLine();
                sb.Append("工艺诊断：").Append(string.Join("；", structuredWarnLines.ToArray()));
            }
            else
            {
                List<string> flatWarns = ExtractStringListFromObj(data, "warnings", 6);
                if (flatWarns.Count > 0)
                {
                    sb.AppendLine();
                    sb.Append("工艺提醒：").Append(string.Join("；", flatWarns.ToArray()));
                }
            }

            string res = sb.ToString().Trim();
            if (supplementOnly && res == "【当前包装刀线工程详情】")
                return "";
            return res;
        }

        private static List<string> ExtractStringListFromObj(Dictionary<string, object> data, string key, int maxItems)
        {
            List<string> list = new List<string>();
            object val;
            if (data == null || !data.TryGetValue(key, out val) || val == null || val is string)
                return list;
            System.Collections.IEnumerable en = val as System.Collections.IEnumerable;
            if (en == null) return list;
            foreach (object item in en)
            {
                if (item == null) continue;
                string s = item.ToString().Trim();
                if (s.Length > 0)
                {
                    list.Add(s);
                    if (list.Count >= maxItems) break;
                }
            }
            return list;
        }

        private static List<string> ExtractStructuredWarningSummaries(Dictionary<string, object> data, int maxItems)
        {
            List<string> list = new List<string>();
            object val;
            if (data == null || !data.TryGetValue("structuredWarnings", out val) || val == null)
                return list;
            System.Collections.IEnumerable en = val as System.Collections.IEnumerable;
            if (en == null) return list;
            foreach (object item in en)
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null) continue;
                string msg = GetArgString(row, "message");
                if (string.IsNullOrWhiteSpace(msg)) continue;
                string pName = GetArgString(row, "paramName");
                string sugDisp = GetArgString(row, "suggestedDisplay");
                bool autoFix = false;
                TryGetArgBool(row, out autoFix, "autoFixable");
                string line = msg;
                if (!string.IsNullOrEmpty(pName) && !string.IsNullOrEmpty(sugDisp))
                    line += " [建议 " + pName + "=" + sugDisp + (autoFix ? ", 可自动修复" : "") + "]";
                list.Add(line);
                if (list.Count >= maxItems) break;
            }
            return list;
        }

        private string ResolveActiveDielineTaskId()
        {
            if (ResolveActiveTaskId == null)
                return "";
            try
            {
                string id = ResolveActiveTaskId("dieline");
                return string.IsNullOrWhiteSpace(id) ? "" : id.Trim();
            }
            catch
            {
                return "";
            }
        }

        public bool ShouldUseOnline()
        {
            if (_settings == null || _openAiClient == null)
                return false;
            if (string.IsNullOrWhiteSpace(_settings.BaseUrl) || string.IsNullOrWhiteSpace(_settings.Model))
                return false;
            if (_settings.HasApiKey())
                return true;
            return OpenAiClient.IsLocalEndpoint(_settings.BaseUrl);
        }

        public void ResetConversation()
        {
            lock (_sync)
            {
                _entries.Clear();
                _entriesById.Clear();
                _pendingById.Clear();
                _conversationHistory.Clear();
                _aliasMap.Clear();
                _isBusy = false;
                _lastPrivacyDisclosure = "";
                ClearStagedProofPairLocked();
            }

            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.ConversationReset;
            update.IsBusy = false;
            update.SourceEngine = LastEngine;
            RaiseUpdate(update);
        }

        public AiChatEntry AddUserEntry(string text, IList<string> attachmentPaths, AiEngineSource? engineOverride)
        {
            List<AiAttachment> attachments = BuildAttachments(attachmentPaths);
            string trimmed = (text ?? "").Trim();
            AiEngineSource eng = engineOverride.HasValue
                ? engineOverride.Value
                : (ShouldUseOnline() ? AiEngineSource.Online : AiEngineSource.Offline);

            AiChatEntry userEntry = new AiChatEntry();
            userEntry.Role = ChatMessageRole.User;
            userEntry.Text = trimmed.Length > 0 ? trimmed : ("已添加 " + attachments.Count + " 个文件");
            userEntry.Attachments = attachments;
            userEntry.CardKind = AiCardKind.None;
            userEntry.SourceEngine = eng;
            AddEntry(userEntry);
            return userEntry;
        }

        public AiChatEntry AddAssistantEntry(string text, AiEngineSource engine, bool showExamples, bool showSettings)
        {
            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Assistant;
            entry.Text = text ?? "";
            entry.CardKind = AiCardKind.None;
            entry.SourceEngine = engine;
            entry.ShowExampleHints = showExamples;
            entry.ShowSettingsAction = showSettings;
            AddEntry(entry);
            return entry;
        }

        public AiChatEntry AddChoiceEntry(AiChoicePayload choice, AiEngineSource engine)
        {
            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Assistant;
            entry.CardKind = AiCardKind.Choice;
            entry.Choice = choice;
            entry.Text = choice != null ? (choice.Title ?? "") : "";
            entry.SourceEngine = engine;
            AddEntry(entry);
            return entry;
        }

        public void MarkChoiceResolved(string entryId, string summary)
        {
            AiChatEntry entry = null;
            lock (_sync)
            {
                if (!string.IsNullOrEmpty(entryId))
                    _entriesById.TryGetValue(entryId, out entry);
            }
            if (entry != null && entry.Choice != null)
            {
                entry.Choice.Resolved = true;
                entry.Choice.ResolvedSummary = summary ?? "";
                UpdateEntry(entry);
            }
        }

        public AiPendingConfirmation EnqueueProofPairingConfirmation(
            string oldFile,
            string newFile,
            string mode,
            bool? autoAlign,
            bool? useOcr,
            IList<string> extraFiles,
            AiEngineSource engine)
        {
            string normMode = NormalizeProofMode(mode);
            bool effAlign = autoAlign.HasValue ? autoAlign.Value : true;
            bool effOcr = useOcr.HasValue ? useOcr.Value : false;

            Dictionary<string, object> args = new Dictionary<string, object>();
            args["oldFile"] = oldFile ?? "";
            args["newFile"] = newFile ?? "";
            args["mode"] = normMode;
            args["autoAlign"] = effAlign;
            args["useOcr"] = effOcr;

            AiPendingConfirmation pending = CreateProofPairingPending(
                args,
                "",
                extraFiles,
                engine);
            return pending;
        }

        /// <summary>
        /// Explicitly creates a task-bound confirmation card (useful for host workflows and immutable TaskId tests).
        /// </summary>
        public AiPendingConfirmation EnqueueTaskBoundConfirmation(
            string toolName,
            Dictionary<string, object> args,
            string boundTaskId,
            AiEngineSource engine)
        {
            IAiTool tool = FindTool(toolName);
            Dictionary<string, object> safeArgs = OutputPathGuard.CloneDictionary(args);
            if (!string.IsNullOrWhiteSpace(boundTaskId))
                safeArgs["_targetTaskId"] = boundTaskId.Trim();

            AiConfirmationSpec spec = null;
            if (tool != null)
            {
                try { spec = tool.BuildConfirmation(safeArgs); }
                catch { spec = null; }
            }
            if (spec == null)
            {
                spec = tool != null
                    ? BuildFallbackConfirmationSpec(tool, safeArgs)
                    : new AiConfirmationSpec { Title = "确认执行：" + toolName, Summary = "确认执行操作" };
            }

            AiPendingConfirmation pending = new AiPendingConfirmation();
            pending.ToolName = toolName ?? "";
            pending.ToolArgs = OutputPathGuard.CloneDictionary(safeArgs);
            pending.ParameterSnapshot = OutputPathGuard.CloneDictionary(safeArgs);
            pending.Spec = spec;
            pending.Status = AiConfirmationStatus.Pending;
            pending.TargetPluginKey = tool != null ? (tool.PluginKey ?? "") : "";
            if (!string.IsNullOrWhiteSpace(boundTaskId))
            {
                pending.TargetTaskId = boundTaskId.Trim();
                pending.WasBoundToExistingTask = true;
            }

            AiChatEntry card = new AiChatEntry();
            card.Role = ChatMessageRole.Assistant;
            card.Text = spec.Summary ?? ("请确认执行 " + pending.ToolName);
            card.CardKind = AiCardKind.Confirmation;
            card.Confirmation = pending;
            card.ConfirmationId = pending.Id;
            card.TargetTaskId = pending.TargetTaskId;
            card.SourceEngine = engine;
            card.ToolName = pending.ToolName;
            pending.EntryId = card.Id;

            lock (_sync)
            {
                _pendingById[pending.Id] = pending;
            }
            AddEntry(card);
            return pending;
        }

        public bool SwapProofPairingFiles(string confirmationId)
        {
            AiPendingConfirmation pending = null;
            AiChatEntry entry = null;

            lock (_sync)
            {
                if (string.IsNullOrEmpty(confirmationId) || !_pendingById.TryGetValue(confirmationId, out pending))
                    return false;
                if (pending.Status != AiConfirmationStatus.Pending || !pending.IsProofPairing)
                    return false;

                string tmp = pending.ProofOldFile;
                pending.ProofOldFile = pending.ProofNewFile;
                pending.ProofNewFile = tmp;
                pending.Revision++;

                SyncProofPendingArgsLocked(pending);
                _entriesById.TryGetValue(pending.EntryId, out entry);
            }

            if (entry != null)
                UpdateEntry(entry);
            return true;
        }

        public bool UpdateProofPairingFiles(string confirmationId, string oldFile, string newFile)
        {
            if (string.IsNullOrWhiteSpace(oldFile) || string.IsNullOrWhiteSpace(newFile))
                return false;

            AiPendingConfirmation pending = null;
            AiChatEntry entry = null;

            lock (_sync)
            {
                if (string.IsNullOrEmpty(confirmationId) || !_pendingById.TryGetValue(confirmationId, out pending))
                    return false;
                if (pending.Status != AiConfirmationStatus.Pending || !pending.IsProofPairing)
                    return false;

                pending.ProofOldFile = oldFile.Trim();
                pending.ProofNewFile = newFile.Trim();
                pending.Revision++;

                SyncProofPendingArgsLocked(pending);
                _entriesById.TryGetValue(pending.EntryId, out entry);
            }

            if (entry != null)
                UpdateEntry(entry);
            return true;
        }

        public AiPendingConfirmation GetConfirmation(string confirmationId)
        {
            if (string.IsNullOrEmpty(confirmationId))
                return null;
            lock (_sync)
            {
                AiPendingConfirmation p;
                return _pendingById.TryGetValue(confirmationId, out p) ? p : null;
            }
        }

        public async Task<AiEngineSource> SendUserMessageAsync(
            string text,
            IList<string> attachmentPaths,
            CancellationToken ct)
        {
            string trimmed = (text ?? "").Trim();
            List<AiAttachment> attachments = BuildAttachments(attachmentPaths);

            if (trimmed.Length == 0 && attachments.Count == 0)
                return LastEngine;

            AiChatEntry userEntry = new AiChatEntry();
            userEntry.Role = ChatMessageRole.User;
            userEntry.Text = trimmed.Length > 0 ? trimmed : ("已添加 " + attachments.Count + " 个文件");
            userEntry.Attachments = attachments;
            userEntry.CardKind = AiCardKind.None;

            bool useOnline = ShouldUseOnline();
            userEntry.SourceEngine = useOnline ? AiEngineSource.Online : AiEngineSource.Offline;

            lock (_sync)
            {
                _lastEngine = userEntry.SourceEngine;
                ClearStagedProofPairLocked();
            }

            AddEntry(userEntry);
            TryRecordRecentPrompt(trimmed);

            SetBusy(true, useOnline ? "正在连接在线 AI…" : "正在解析本地指令…", userEntry.SourceEngine);

            int pendingBeforeTurn = PendingConfirmations.Count;

            try
            {
                if (useOnline)
                {
                    AiChatEntry liveEntry = new AiChatEntry();
                    liveEntry.Role = ChatMessageRole.Assistant;
                    liveEntry.CardKind = AiCardKind.None;
                    liveEntry.SourceEngine = AiEngineSource.Online;
                    liveEntry.IsStreaming = true;
                    liveEntry.IsBusy = true;
                    liveEntry.LiveStatusText = "正在连接在线模型…";
                    liveEntry.SourceUserPrompt = trimmed;
                    liveEntry.SourceUserAttachments = attachmentPaths != null ? new List<string>(attachmentPaths) : new List<string>();

                    OpenAiLoopResult loopResult = await RunOnlineTurnAsync(trimmed, attachments, liveEntry, ct).ConfigureAwait(false);
                    if (loopResult.Success)
                    {
                        FinalizeLiveEntry(liveEntry, loopResult);
                        return AiEngineSource.Online;
                    }

                    // NEVER auto-replay or fall back if user cancelled, a write started, or a confirmation was emitted!
                    if (ct.IsCancellationRequested || loopResult.Cancelled)
                    {
                        FinalizeOrConvertLiveEntryOnStop(liveEntry, "已停止本次请求。");
                        return AiEngineSource.Online;
                    }

                    bool hasNewPending = PendingConfirmations.Count > pendingBeforeTurn;
                    if (loopResult.WriteToolStarted || loopResult.PausedForConfirmation || hasNewPending)
                    {
                        FinalizeOrConvertLiveEntryOnError(
                            liveEntry,
                            "在线执行中断：" + (loopResult.ErrorMessage ?? "未知错误") + "（已产生操作状态，未自动重放）。",
                            trimmed,
                            attachmentPaths,
                            false);
                        return AiEngineSource.Online;
                    }

                    string fallbackReason = loopResult.ErrorMessage ?? "在线服务不可用";
                    Dictionary<string, object> fallbackDielineCtx = TryCaptureActiveDielineData();
                    AiRoutePlan offlineCheck = _offlineRouter.Route(trimmed, attachments, fallbackDielineCtx);
                    bool canSafeFallback = offlineCheck != null
                        && offlineCheck.Matched
                        && (
                            (!offlineCheck.NeedsOnlineReasoning && offlineCheck.Confidence >= 0.75)
                            || (offlineCheck.IsAdvisoryQuery
                                && (offlineCheck.Steps == null || offlineCheck.Steps.Count == 0)
                                && !string.IsNullOrWhiteSpace(offlineCheck.ReplyText))
                        );
                    if (canSafeFallback)
                    {
                        lock (_sync)
                        {
                            _lastEngine = AiEngineSource.Offline;
                        }
                        if (HasSubstantialLiveContent(liveEntry))
                        {
                            liveEntry.IsStreaming = false;
                            liveEntry.IsBusy = false;
                            liveEntry.IsThinkingLive = false;
                            liveEntry.LiveStatusText = "";
                            UpdateEntry(liveEntry);

                            AiChatEntry notice = new AiChatEntry();
                            notice.Role = ChatMessageRole.Assistant;
                            notice.Text = "在线模型暂不可用（" + fallbackReason + "），已自动切换至离线引擎。";
                            notice.SourceEngine = AiEngineSource.Offline;
                            notice.CardKind = AiCardKind.ToolTrace;
                            AddEntry(notice);
                        }
                        else
                        {
                            liveEntry.IsStreaming = false;
                            liveEntry.IsBusy = false;
                            liveEntry.IsThinkingLive = false;
                            liveEntry.LiveStatusText = "";
                            liveEntry.Text = "在线模型暂不可用（" + fallbackReason + "），已自动切换至离线引擎。";
                            liveEntry.SourceEngine = AiEngineSource.Offline;
                            liveEntry.CardKind = AiCardKind.ToolTrace;
                            UpdateEntry(liveEntry);
                        }

                        await RunOfflinePlanAsync(trimmed, offlineCheck, ct).ConfigureAwait(false);
                        return AiEngineSource.Offline;
                    }

                    FinalizeOrConvertLiveEntryOnError(
                        liveEntry,
                        "在线模型请求失败：" + fallbackReason,
                        trimmed,
                        attachmentPaths,
                        true);
                    return AiEngineSource.Online;
                }
                else
                {
                    Dictionary<string, object> offlineDielineCtx = TryCaptureActiveDielineData();
                    AiRoutePlan plan = _offlineRouter.Route(trimmed, attachments, offlineDielineCtx);
                    await RunOfflinePlanAsync(trimmed, plan, ct).ConfigureAwait(false);
                    return AiEngineSource.Offline;
                }
            }
            catch (OperationCanceledException)
            {
                AddStoppedEntry("已停止当前任务。", LastEngine);
                return LastEngine;
            }
            catch (Exception ex)
            {
                AddRetryableErrorEntry(
                    "处理异常：" + ex.GetBaseException().Message,
                    LastEngine,
                    trimmed,
                    attachmentPaths,
                    true);
                return LastEngine;
            }
            finally
            {
                SetBusy(false, "就绪", LastEngine);
            }
        }

        private async Task<OpenAiLoopResult> RunOnlineTurnAsync(
            string userText,
            List<AiAttachment> attachments,
            AiChatEntry liveEntry,
            CancellationToken ct)
        {
            IList<PluginDescriptor> plugins = GetPluginDescriptors();

            // Register all attachments in session alias map and compute privacy disclosure BEFORE sending anything online.
            string disclosure = _aliasMap.BuildDisclosureSummary(attachments);
            lock (_sync)
            {
                _lastPrivacyDisclosure = disclosure;
            }
            if (attachments != null && attachments.Count > 0)
            {
                AiChatEntry privacyNotice = new AiChatEntry();
                privacyNotice.Role = ChatMessageRole.Assistant;
                privacyNotice.Text = disclosure;
                privacyNotice.SourceEngine = AiEngineSource.Online;
                privacyNotice.CardKind = AiCardKind.ToolTrace;
                AddEntry(privacyNotice);
            }

            // Add the live streaming assistant turn card immediately so the user sees real-time progress!
            AddEntry(liveEntry);

            string liveWorkspaceContext = "";
            bool visionEnabled = _settings == null || _settings.AiAllowWorkspaceVision;
            if (visionEnabled && CaptureLiveWorkspaceContext != null)
            {
                try { liveWorkspaceContext = CaptureLiveWorkspaceContext() ?? ""; }
                catch { liveWorkspaceContext = ""; }
            }

            // Always supplement textual packaging engineering state (inner/outer dims, applicableParams,
            // structured warnings) from active dieline session even when screenshot vision is disabled or headless.
            Dictionary<string, object> activeDielineData = TryCaptureActiveDielineData();
            if (activeDielineData != null)
            {
                bool alreadyHasDielineSummary = !string.IsNullOrWhiteSpace(liveWorkspaceContext)
                    && liveWorkspaceContext.IndexOf("包装刀线", StringComparison.OrdinalIgnoreCase) >= 0;
                string engBlock = BuildActiveDielineEngineeringContext(activeDielineData, alreadyHasDielineSummary);
                if (!string.IsNullOrWhiteSpace(engBlock))
                {
                    liveWorkspaceContext = string.IsNullOrWhiteSpace(liveWorkspaceContext)
                        ? engBlock
                        : (liveWorkspaceContext.TrimEnd() + Environment.NewLine + engBlock);
                }
            }

            IList<IAiTool> availableTools = GetAllAvailableTools();
            string systemPrompt = OpenAiClient.BuildSystemPrompt(plugins, attachments, _aliasMap, liveWorkspaceContext);
            string packGuidance = BuildPackagingPipelineGuidance(availableTools);
            if (!string.IsNullOrWhiteSpace(packGuidance))
                systemPrompt = systemPrompt + Environment.NewLine + Environment.NewLine + packGuidance;

            // Read user-attached image files (PNG/JPG/WEBP/BMP) for multimodal vision if present
            List<KeyValuePair<string, string>> attachedImages = LoadAttachedVisionImages(attachments);

            // Build a turn-local transactional copy of conversation history so background mutations
            // never race with UI/export and failed turns never pollute _conversationHistory!
            List<Dictionary<string, object>> workingHistory;
            lock (_sync)
            {
                workingHistory = new List<Dictionary<string, object>>(_conversationHistory.Count + 2);
                for (int i = 0; i < _conversationHistory.Count; i++)
                    workingHistory.Add(_conversationHistory[i]);
            }

            Dictionary<string, object> sysMsg = new Dictionary<string, object>();
            sysMsg["role"] = "system";
            sysMsg["content"] = systemPrompt;

            if (workingHistory.Count == 0)
            {
                workingHistory.Add(sysMsg);
            }
            else
            {
                Dictionary<string, object> first = workingHistory[0];
                object roleObj;
                if (first.TryGetValue("role", out roleObj) && string.Equals(roleObj as string, "system", StringComparison.OrdinalIgnoreCase))
                    workingHistory[0] = sysMsg;
                else
                    workingHistory.Insert(0, sysMsg);
            }

            StringBuilder userContent = new StringBuilder();
            if (!string.IsNullOrEmpty(userText))
                userContent.Append(_aliasMap.RedactText(userText));
            if (attachments != null && attachments.Count > 0)
            {
                if (userContent.Length > 0)
                    userContent.AppendLine();
                userContent.Append("附带文件别名：");
                for (int i = 0; i < attachments.Count; i++)
                {
                    if (i > 0)
                        userContent.Append(", ");
                    string alias = _aliasMap.RegisterAttachment(attachments[i]);
                    string meta = _aliasMap.GetMetadata(alias);
                    userContent.Append(string.IsNullOrEmpty(meta) ? alias : (alias + " (" + meta + ")"));
                }
            }

            string userTextPayload = userContent.ToString();
            Dictionary<string, object> userMsg = attachedImages.Count > 0
                ? OpenAiClient.BuildMultimodalUserMessage(userTextPayload, attachedImages)
                : new Dictionary<string, object> { { "role", "user" }, { "content", userTextPayload } };
            workingHistory.Add(userMsg);
            TrimHistoryList(workingHistory, MaxHistoryTurnsToSend);
            List<Dictionary<string, object>> historySnapshot = workingHistory;

            IList<IAiTool> tools = GetAllAvailableTools();
            string apiKey = "";
            try { apiKey = _settings.GetApiKey(); } catch { apiKey = ""; }

            object streamSync = new object();
            System.Diagnostics.Stopwatch thinkSw = new System.Diagnostics.Stopwatch();
            long accumulatedThinkMs = 0;
            StringBuilder liveThinkSb = new StringBuilder();
            StringBuilder liveTextSb = new StringBuilder();
            bool clearTextOnNextContent = false;
            List<AiQuickOption> pendingQuickOptions = new List<AiQuickOption>();

            OpenAiStreamCallbacks callbacks = new OpenAiStreamCallbacks();
            callbacks.OnRoundStarted = delegate(int round)
            {
                lock (streamSync)
                {
                    if (round > 0)
                        clearTextOnNextContent = true;
                }
            };
            callbacks.OnStatus = delegate(string status)
            {
                if (string.IsNullOrWhiteSpace(status)) return;
                lock (streamSync)
                {
                    liveEntry.LiveStatusText = status;
                }
                RaiseStatus(status, AiEngineSource.Online);
                RaiseStreamingUpdate(liveEntry);
            };
            callbacks.OnThinkingDelta = delegate(string delta)
            {
                if (string.IsNullOrEmpty(delta)) return;
                lock (streamSync)
                {
                    if (!thinkSw.IsRunning) thinkSw.Start();
                    liveEntry.IsThinkingLive = true;
                    liveThinkSb.Append(delta);
                    liveEntry.ThinkingContent = liveThinkSb.ToString();
                    liveEntry.ThinkingDurationMs = accumulatedThinkMs + thinkSw.ElapsedMilliseconds;
                    liveEntry.LiveStatusText = "思考中…";
                }
                RaiseStreamingUpdate(liveEntry);
            };
            callbacks.OnContentDelta = delegate(string delta)
            {
                if (string.IsNullOrEmpty(delta)) return;
                lock (streamSync)
                {
                    if (thinkSw.IsRunning)
                    {
                        thinkSw.Stop();
                        accumulatedThinkMs += thinkSw.ElapsedMilliseconds;
                        thinkSw.Reset();
                    }
                    liveEntry.IsThinkingLive = false;
                    if (clearTextOnNextContent)
                    {
                        liveTextSb.Length = 0;
                        clearTextOnNextContent = false;
                    }
                    liveTextSb.Append(delta);
                    liveEntry.Text = liveTextSb.ToString();
                    liveEntry.LiveStatusText = "正在输出回复…";
                }
                RaiseStreamingUpdate(liveEntry);
            };

            OpenAiLoopResult res = await _openAiClient.RunToolLoopAsync(
                _settings.BaseUrl,
                apiKey,
                _settings.Model,
                historySnapshot,
                tools,
                async delegate(AiToolCall call, CancellationToken token)
                {
                    lock (streamSync)
                    {
                        if (thinkSw.IsRunning)
                        {
                            thinkSw.Stop();
                            accumulatedThinkMs += thinkSw.ElapsedMilliseconds;
                            thinkSw.Reset();
                        }
                        liveEntry.IsThinkingLive = false;
                    }
                    AiToolDispatchOutcome dispatch = await DispatchToolAsync(call.Name, call.Arguments, call.Id, AiEngineSource.Online, liveEntry, token).ConfigureAwait(false);
                    CollectPendingQuickOptions(call.Name, dispatch, pendingQuickOptions, streamSync);
                    return dispatch;
                },
                callbacks,
                _aliasMap,
                ct).ConfigureAwait(false);

            lock (streamSync)
            {
                if (thinkSw.IsRunning)
                {
                    thinkSw.Stop();
                    accumulatedThinkMs += thinkSw.ElapsedMilliseconds;
                    thinkSw.Reset();
                }
                if (accumulatedThinkMs > liveEntry.ThinkingDurationMs)
                    liveEntry.ThinkingDurationMs = accumulatedThinkMs;
                if (res != null && res.Success && pendingQuickOptions.Count > 0)
                {
                    liveEntry.QuickOptions = new List<AiQuickOption>(pendingQuickOptions);
                }
            }

            if (res != null)
            {
                res.PrivacyDisclosure = disclosure;
                if (res.Success || res.PausedForConfirmation || res.WriteToolStarted)
                {
                    CompactStoredMultimodalImages(historySnapshot);
                    TrimHistoryList(historySnapshot, MaxHistoryTurnsToSend);
                    lock (_sync)
                    {
                        _conversationHistory.Clear();
                        for (int i = 0; i < historySnapshot.Count; i++)
                            _conversationHistory.Add(historySnapshot[i]);
                    }
                }
            }
            return res;
        }

        private static bool HasSubstantialLiveContent(AiChatEntry entry)
        {
            if (entry == null) return false;
            return !string.IsNullOrWhiteSpace(entry.Text)
                || !string.IsNullOrWhiteSpace(entry.ThinkingContent)
                || (entry.OperationSteps != null && entry.OperationSteps.Count > 0);
        }

        private void FinalizeLiveEntry(AiChatEntry liveEntry, OpenAiLoopResult loopResult)
        {
            if (liveEntry == null) return;
            liveEntry.IsStreaming = false;
            liveEntry.IsBusy = false;
            liveEntry.IsThinkingLive = false;
            liveEntry.LiveStatusText = "";
            if (loopResult != null)
            {
                if (!string.IsNullOrWhiteSpace(loopResult.ThinkingContent))
                    liveEntry.ThinkingContent = loopResult.ThinkingContent;
                if (loopResult.ThinkingDurationMs > liveEntry.ThinkingDurationMs)
                    liveEntry.ThinkingDurationMs = loopResult.ThinkingDurationMs;
                if (!string.IsNullOrWhiteSpace(loopResult.ReplyText))
                    liveEntry.Text = loopResult.ReplyText;
            }
            UpdateEntry(liveEntry);
        }

        private void FinalizeOrConvertLiveEntryOnStop(AiChatEntry liveEntry, string message)
        {
            if (liveEntry != null && !HasSubstantialLiveContent(liveEntry))
            {
                liveEntry.IsStreaming = false;
                liveEntry.IsBusy = false;
                liveEntry.IsThinkingLive = false;
                liveEntry.LiveStatusText = "";
                liveEntry.CardKind = AiCardKind.Error;
                liveEntry.IsStopped = true;
                liveEntry.Text = message ?? "已停止本次请求。";
                UpdateEntry(liveEntry);
                return;
            }
            if (liveEntry != null)
            {
                liveEntry.IsStreaming = false;
                liveEntry.IsBusy = false;
                liveEntry.IsThinkingLive = false;
                liveEntry.LiveStatusText = "";
                UpdateEntry(liveEntry);
            }
            AddStoppedEntry(message ?? "已停止本次请求。", AiEngineSource.Online);
        }

        private void FinalizeOrConvertLiveEntryOnError(
            AiChatEntry liveEntry,
            string message,
            string retryPrompt,
            IList<string> retryAttachments,
            bool showSettings)
        {
            if (liveEntry != null && !HasSubstantialLiveContent(liveEntry))
            {
                liveEntry.IsStreaming = false;
                liveEntry.IsBusy = false;
                liveEntry.IsThinkingLive = false;
                liveEntry.LiveStatusText = "";
                liveEntry.CardKind = AiCardKind.Error;
                liveEntry.Text = message ?? "";
                liveEntry.IsRetryable = !string.IsNullOrWhiteSpace(retryPrompt) || (retryAttachments != null && retryAttachments.Count > 0);
                liveEntry.RetryPrompt = retryPrompt ?? "";
                liveEntry.RetryAttachments = retryAttachments != null ? new List<string>(retryAttachments) : new List<string>();
                liveEntry.ShowSettingsAction = showSettings;
                UpdateEntry(liveEntry);
                return;
            }
            if (liveEntry != null)
            {
                liveEntry.IsStreaming = false;
                liveEntry.IsBusy = false;
                liveEntry.IsThinkingLive = false;
                liveEntry.LiveStatusText = "";
                UpdateEntry(liveEntry);
            }
            AddRetryableErrorEntry(message, AiEngineSource.Online, retryPrompt, retryAttachments, showSettings);
        }

        private async Task RunOfflinePlanAsync(string userText, AiRoutePlan plan, CancellationToken ct)
        {
            if (plan == null)
                return;

            // Special 7.0 route: 2 real files for proof -> emit inline pairing confirmation card directly without calling proof_set_files!
            if (plan.NeedsProofPairing && !string.IsNullOrEmpty(plan.ProofOldFile) && !string.IsNullOrEmpty(plan.ProofNewFile))
            {
                EnqueueProofPairingConfirmation(
                    plan.ProofOldFile,
                    plan.ProofNewFile,
                    plan.ProofMode,
                    plan.ProofAutoAlign,
                    plan.ProofUseOcr,
                    null,
                    AiEngineSource.Offline);
                return;
            }

            if (!string.IsNullOrWhiteSpace(plan.ReplyText))
            {
                AiChatEntry reply = new AiChatEntry();
                reply.Role = ChatMessageRole.Assistant;
                reply.Text = plan.ReplyText;
                reply.SourceEngine = AiEngineSource.Offline;
                reply.CardKind = AiCardKind.None;
                reply.ShowExampleHints = !plan.Matched;
                reply.ShowSettingsAction = !plan.Matched;
                AddEntry(reply);
            }

            if (!plan.Matched || plan.Steps == null || plan.Steps.Count == 0)
            {
                MirrorOfflineTurnToHistory(userText, plan.ReplyText, null);
                return;
            }

            List<string> stepSummaries = new List<string>();
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                AiRouteStep step = plan.Steps[i];
                if (step == null || string.IsNullOrWhiteSpace(step.ToolName))
                    continue;

                AiToolDispatchOutcome outcome = await DispatchToolAsync(
                    step.ToolName,
                    step.Args ?? new Dictionary<string, object>(),
                    "offline_" + i,
                    AiEngineSource.Offline,
                    null,
                    ct).ConfigureAwait(false);

                if (outcome != null && outcome.Result != null)
                {
                    stepSummaries.Add(BuildOfflineStepHistorySummary(step.ToolName, outcome.Result));
                }

                if (outcome.WaitingForConfirmation)
                    break;
                if (outcome.Result != null && !outcome.Result.Success)
                    break;
            }

            MirrorOfflineTurnToHistory(userText, plan.ReplyText, stepSummaries);
        }

        private static string BuildOfflineStepHistorySummary(string toolName, AiToolResult res)
        {
            if (res == null)
                return "";
            StringBuilder sb = new StringBuilder();
            sb.Append(toolName).Append(": ").Append(res.Message ?? "");
            if (res.Data != null && toolName.StartsWith("dieline_", StringComparison.OrdinalIgnoreCase))
            {
                string inL = GetArgString(res.Data, "effectiveInnerL");
                string inW = GetArgString(res.Data, "effectiveInnerW");
                string inH = GetArgString(res.Data, "effectiveInnerH");
                if (!string.IsNullOrEmpty(inL) && !string.IsNullOrEmpty(inW))
                {
                    sb.Append(" [内尺寸 ").Append(inL).Append("×").Append(inW);
                    if (!string.IsNullOrEmpty(inH)) sb.Append("×").Append(inH);
                    sb.Append("mm]");
                }
                List<string> warns = ExtractStringListFromObj(res.Data, "warnings", 3);
                if (warns.Count > 0)
                {
                    sb.Append(" [警告: ").Append(string.Join("；", warns.ToArray())).Append("]");
                }
            }
            return sb.ToString();
        }

        private void MirrorOfflineTurnToHistory(string userText, string replyText, List<string> stepSummaries)
        {
            if (string.IsNullOrWhiteSpace(userText))
                return;
            StringBuilder assistantSb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(replyText))
                assistantSb.Append(replyText.Trim());
            if (stepSummaries != null && stepSummaries.Count > 0)
            {
                for (int i = 0; i < stepSummaries.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(stepSummaries[i])) continue;
                    if (assistantSb.Length > 0) assistantSb.AppendLine();
                    assistantSb.Append(stepSummaries[i].Trim());
                }
            }
            string assistantBody = assistantSb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(assistantBody))
                return;

            lock (_sync)
            {
                Dictionary<string, object> uMsg = new Dictionary<string, object>();
                uMsg["role"] = "user";
                uMsg["content"] = _aliasMap.RedactText(userText.Trim());
                _conversationHistory.Add(uMsg);

                Dictionary<string, object> aMsg = new Dictionary<string, object>();
                aMsg["role"] = "assistant";
                aMsg["content"] = _aliasMap.RedactText(assistantBody);
                _conversationHistory.Add(aMsg);

                TrimConversationHistoryLocked(MaxHistoryTurnsToSend);
            }
        }

        private async Task<AiToolDispatchOutcome> DispatchToolAsync(
            string toolName,
            Dictionary<string, object> args,
            string toolCallId,
            AiEngineSource engine,
            AiChatEntry hostLiveEntry,
            CancellationToken ct)
        {
            AiToolDispatchOutcome outcome = new AiToolDispatchOutcome();
            IAiTool tool = FindTool(toolName);
            if (tool == null)
            {
                AiToolResult fail = AiToolResult.Fail("未找到工具：" + toolName);
                if (hostLiveEntry != null)
                {
                    AiOperationStep failStep = new AiOperationStep
                    {
                        ToolName = toolName ?? "",
                        DisplayLabel = GetToolDisplayLabel(toolName),
                        ResultSummary = fail.Message,
                        IsRunning = false,
                        IsSuccess = false,
                        IsError = true
                    };
                    lock (_sync) { hostLiveEntry.OperationSteps.Add(failStep); }
                    UpdateEntry(hostLiveEntry);
                }
                else
                {
                    AddErrorEntry(fail.Message, engine, toolName);
                }
                outcome.Executed = true;
                outcome.Result = fail;
                return outcome;
            }

            Dictionary<string, object> safeArgs = OutputPathGuard.CloneDictionary(args);

            // Auto-bind active-dieline-targeted calls to the active dieline TaskId when none was passed explicitly.
            if (IsActiveDielineTargetedTool(tool.Name))
            {
                string explicitDielineId = GetArgString(safeArgs, "_targetTaskId", "targetTaskId");
                if (string.IsNullOrWhiteSpace(explicitDielineId))
                {
                    string activeDielineId = ResolveActiveDielineTaskId();
                    if (!string.IsNullOrWhiteSpace(activeDielineId))
                        safeArgs["_targetTaskId"] = activeDielineId;
                }
            }

            // 7.0 Proof Staging & Pairing Gate (applies to BOTH online and offline tool calls for real user files!)
            if (string.Equals(tool.Name, "proof_set_files", StringComparison.OrdinalIgnoreCase))
            {
                string oldFile = GetArgString(safeArgs, "oldFile", "before");
                string newFile = GetArgString(safeArgs, "newFile", "after");
                bool isSample = IsSampleToken(oldFile) || IsSampleToken(newFile);
                if (!isSample && (!string.IsNullOrWhiteSpace(oldFile) || !string.IsNullOrWhiteSpace(newFile)))
                {
                    lock (_sync)
                    {
                        if (!string.IsNullOrWhiteSpace(oldFile)) _stagedProofOldFile = oldFile.Trim();
                        if (!string.IsNullOrWhiteSpace(newFile)) _stagedProofNewFile = newFile.Trim();
                        string modeArg = GetArgString(safeArgs, "mode");
                        if (!string.IsNullOrWhiteSpace(modeArg)) _stagedProofMode = NormalizeProofMode(modeArg);
                        bool bv;
                        if (TryGetArgBool(safeArgs, out bv, "autoAlign", "align")) _stagedProofAutoAlign = bv;
                        if (TryGetArgBool(safeArgs, out bv, "useOcr", "ocr")) _stagedProofUseOcr = bv;
                    }
                    outcome.Executed = true;
                    outcome.Result = AiToolResult.Ok("已暂存包装校验的新旧文件配对，等待核对顺序后执行。");
                    return outcome;
                }
            }

            if (string.Equals(tool.Name, "proof_run_compare", StringComparison.OrdinalIgnoreCase))
            {
                string oldFile = GetArgString(safeArgs, "oldFile", "before");
                string newFile = GetArgString(safeArgs, "newFile", "after");
                string modeArg = GetArgString(safeArgs, "mode");
                bool hasAlign = false;
                bool alignVal = true;
                bool hasOcr = false;
                bool ocrVal = false;
                hasAlign = TryGetArgBool(safeArgs, out alignVal, "autoAlign", "align");
                hasOcr = TryGetArgBool(safeArgs, out ocrVal, "useOcr", "ocr");

                lock (_sync)
                {
                    if (string.IsNullOrWhiteSpace(oldFile) && !string.IsNullOrWhiteSpace(_stagedProofOldFile))
                        oldFile = _stagedProofOldFile;
                    if (string.IsNullOrWhiteSpace(newFile) && !string.IsNullOrWhiteSpace(_stagedProofNewFile))
                        newFile = _stagedProofNewFile;
                    if (string.IsNullOrWhiteSpace(modeArg) && !string.IsNullOrWhiteSpace(_stagedProofMode))
                        modeArg = _stagedProofMode;
                    if (!hasAlign && _stagedProofAutoAlign.HasValue)
                    {
                        alignVal = _stagedProofAutoAlign.Value;
                        hasAlign = true;
                    }
                    if (!hasOcr && _stagedProofUseOcr.HasValue)
                    {
                        ocrVal = _stagedProofUseOcr.Value;
                        hasOcr = true;
                    }
                }

                bool isSample = IsSampleToken(oldFile) || IsSampleToken(newFile);
                if (!isSample && !string.IsNullOrWhiteSpace(oldFile) && !string.IsNullOrWhiteSpace(newFile))
                {
                    safeArgs["oldFile"] = oldFile.Trim();
                    safeArgs["newFile"] = newFile.Trim();
                    safeArgs["mode"] = NormalizeProofMode(modeArg);
                    safeArgs["autoAlign"] = hasAlign ? alignVal : true;
                    safeArgs["useOcr"] = hasOcr ? ocrVal : false;

                    AiPendingConfirmation pairingPending = CreateProofPairingPending(safeArgs, toolCallId, null, engine);
                    outcome.WaitingForConfirmation = true;
                    outcome.PendingConfirmation = pairingPending;
                    return outcome;
                }
            }

            bool requiresConfirm = tool.Safety == AiToolSafety.ConfirmBeforeWrite
                && (_settings == null || !_settings.IsAutoExecute());

            if (requiresConfirm)
            {
                string explicitTaskId = GetArgString(safeArgs, "_targetTaskId", "targetTaskId");
                string resolvedBoundTaskId = "";
                if (!string.IsNullOrWhiteSpace(explicitTaskId))
                {
                    resolvedBoundTaskId = explicitTaskId.Trim();
                }
                else if (ResolveActiveTaskId != null && !string.IsNullOrWhiteSpace(tool.PluginKey))
                {
                    try
                    {
                        string activeId = ResolveActiveTaskId(tool.PluginKey);
                        if (!string.IsNullOrWhiteSpace(activeId))
                        {
                            resolvedBoundTaskId = activeId.Trim();
                            safeArgs["_targetTaskId"] = resolvedBoundTaskId;
                        }
                    }
                    catch { }
                }

                AiConfirmationSpec spec = null;
                try
                {
                    spec = tool.BuildConfirmation(safeArgs);
                }
                catch
                {
                    spec = null;
                }

                if (spec == null)
                {
                    spec = BuildFallbackConfirmationSpec(tool, safeArgs);
                }

                AiPendingConfirmation pending = new AiPendingConfirmation();
                pending.ToolName = tool.Name;
                pending.ToolArgs = OutputPathGuard.CloneDictionary(safeArgs);
                pending.ParameterSnapshot = OutputPathGuard.CloneDictionary(safeArgs);
                pending.Spec = spec;
                pending.Status = AiConfirmationStatus.Pending;
                pending.ToolCallId = toolCallId ?? "";
                pending.TargetPluginKey = tool.PluginKey ?? "";

                if (!string.IsNullOrWhiteSpace(resolvedBoundTaskId))
                {
                    pending.TargetTaskId = resolvedBoundTaskId;
                    pending.WasBoundToExistingTask = true;
                    pending.ParameterSnapshot["_targetTaskId"] = pending.TargetTaskId;
                    pending.ToolArgs["_targetTaskId"] = pending.TargetTaskId;
                }

                AiChatEntry card = new AiChatEntry();
                card.Role = ChatMessageRole.Assistant;
                card.Text = spec.Summary ?? ("请确认执行 " + tool.Name);
                card.CardKind = AiCardKind.Confirmation;
                card.Confirmation = pending;
                card.ConfirmationId = pending.Id;
                card.TargetTaskId = pending.TargetTaskId;
                card.SourceEngine = engine;
                card.ToolName = tool.Name;
                pending.EntryId = card.Id;

                lock (_sync)
                {
                    _pendingById[pending.Id] = pending;
                }

                if (hostLiveEntry != null)
                {
                    AiOperationStep waitStep = new AiOperationStep
                    {
                        ToolName = tool.Name,
                        DisplayLabel = GetToolDisplayLabel(tool.Name),
                        ArgsSummary = FormatToolArgsSummary(safeArgs),
                        ResultSummary = "已生成确认卡片，等待确认后执行",
                        IsRunning = false,
                        IsWaitingConfirmation = true
                    };
                    lock (_sync) { hostLiveEntry.OperationSteps.Add(waitStep); }
                    UpdateEntry(hostLiveEntry);
                }

                AddEntry(card);

                outcome.WaitingForConfirmation = true;
                outcome.PendingConfirmation = pending;
                return outcome;
            }

            if (tool.Safety == AiToolSafety.ConfirmBeforeWrite)
            {
                outcome.WriteStarted = true;
            }

            AiToolResult result = hostLiveEntry != null
                ? await ExecuteToolIntoLiveStepAsync(tool, safeArgs, hostLiveEntry, engine, ct).ConfigureAwait(false)
                : await ExecuteToolWithNewCardAsync(tool, safeArgs, engine, ct).ConfigureAwait(false);
            outcome.Executed = true;
            outcome.Result = result;
            return outcome;
        }

        private async Task<AiToolResult> ExecuteToolIntoLiveStepAsync(
            IAiTool tool,
            Dictionary<string, object> args,
            AiChatEntry hostLiveEntry,
            AiEngineSource engine,
            CancellationToken ct)
        {
            string friendlyLabel = GetToolDisplayLabel(tool.Name);
            string argsSummary = FormatToolArgsSummary(args);

            AiOperationStep step = new AiOperationStep();
            step.ToolName = tool.Name;
            step.DisplayLabel = friendlyLabel;
            step.ArgsSummary = argsSummary;
            step.IsRunning = true;
            step.ProgressText = "正在" + friendlyLabel + "…";

            lock (_sync)
            {
                hostLiveEntry.OperationSteps.Add(step);
                hostLiveEntry.LiveStatusText = step.ProgressText;
            }
            UpdateEntry(hostLiveEntry);

            Action<string> progress = delegate(string msg)
            {
                if (string.IsNullOrWhiteSpace(msg))
                    return;
                step.ProgressText = msg;
                hostLiveEntry.LiveStatusText = msg;
                RaiseStreamingUpdate(hostLiveEntry);
            };

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            AiToolResult result;
            try
            {
                result = await Task.Run(delegate()
                {
                    return tool.Execute(args, progress, ct);
                }, ct).ConfigureAwait(false);

                if (result == null)
                    result = AiToolResult.Fail("工具未返回有效结果。");
            }
            catch (OperationCanceledException)
            {
                result = AiToolResult.Fail("已停止当前任务。");
            }
            catch (Exception ex)
            {
                result = AiToolResult.Fail("执行失败：" + ex.GetBaseException().Message);
            }
            sw.Stop();

            step.IsRunning = false;
            step.IsSuccess = result.Success;
            step.IsError = !result.Success;
            step.DurationMs = sw.ElapsedMilliseconds;
            step.ResultSummary = result.Message ?? "";
            step.OutputFolder = result.OutputFolder ?? "";
            step.ReportPath = result.ReportPath ?? "";
            step.NavigateKey = result.NavigateKey ?? "";
            step.TargetTaskId = result.TargetTaskId ?? "";
            if (result.PreviewPaths != null && result.PreviewPaths.Count > 0)
                step.ThumbnailPath = result.PreviewPaths[0] ?? "";

            hostLiveEntry.LiveStatusText = "正在分析结果并规划下一步…";
            UpdateEntry(hostLiveEntry);
            return result;
        }

        public async Task<AiToolResult> ApproveConfirmationAsync(string confirmationId, CancellationToken ct)
        {
            AiPendingConfirmation pending = null;
            AiChatEntry confirmEntry = null;
            Dictionary<string, object> snapshotArgs = null;

            lock (_sync)
            {
                if (string.IsNullOrEmpty(confirmationId) || !_pendingById.TryGetValue(confirmationId, out pending))
                    return AiToolResult.Fail("未找到对应的待确认操作。");
                if (pending.Status != AiConfirmationStatus.Pending)
                    return AiToolResult.Fail("该操作已处理或已失效，无法重复执行。");

                _entriesById.TryGetValue(pending.EntryId, out confirmEntry);
            }

            // Immutable TaskId verification: if bound to an existing task, verify it is STILL OPEN before approving!
            if (pending.WasBoundToExistingTask && !string.IsNullOrEmpty(pending.TargetTaskId))
            {
                bool stillOpen = true;
                if (IsTaskOpen != null)
                {
                    try { stillOpen = IsTaskOpen(pending.TargetTaskId); }
                    catch { stillOpen = false; }
                }
                else if (ResolveTaskSession != null)
                {
                    try { stillOpen = ResolveTaskSession(pending.TargetTaskId) != null; }
                    catch { stillOpen = false; }
                }

                if (!stillOpen)
                {
                    lock (_sync)
                    {
                        pending.Status = AiConfirmationStatus.Cancelled;
                    }
                    AiToolResult closedFail = AiToolResult.Fail("原绑定任务已关闭，本次确认已失效，请重新发起。");
                    if (confirmEntry != null)
                    {
                        confirmEntry.IsBusy = false;
                        confirmEntry.IsStopped = false;
                        confirmEntry.CardKind = AiCardKind.Error;
                        confirmEntry.Result = closedFail;
                        confirmEntry.Text = closedFail.Message;
                        confirmEntry.ProgressText = "已失效";
                        UpdateEntry(confirmEntry);
                    }
                    return closedFail;
                }
            }

            lock (_sync)
            {
                if (pending.Status != AiConfirmationStatus.Pending)
                    return AiToolResult.Fail("该操作已处理或已失效，无法重复执行。");
                pending.Status = AiConfirmationStatus.Approved;
                snapshotArgs = OutputPathGuard.CloneDictionary(
                    pending.ParameterSnapshot != null && pending.ParameterSnapshot.Count > 0
                        ? pending.ParameterSnapshot
                        : pending.ToolArgs);
            }

            if (pending.IsProofPairing)
            {
                snapshotArgs["_proofPairingConfirmed"] = true;
                snapshotArgs["oldFile"] = pending.ProofOldFile ?? "";
                snapshotArgs["newFile"] = pending.ProofNewFile ?? "";
                snapshotArgs["mode"] = NormalizeProofMode(pending.ProofMode);
                snapshotArgs["autoAlign"] = pending.ProofAutoAlign;
                snapshotArgs["useOcr"] = pending.ProofUseOcr;
            }
            if (pending.WasBoundToExistingTask && !string.IsNullOrEmpty(pending.TargetTaskId))
            {
                snapshotArgs["_targetTaskId"] = pending.TargetTaskId;
            }

            IAiTool tool = FindTool(pending.ToolName);
            if (tool == null && !(pending.WasBoundToExistingTask && ResolveTaskSession != null))
            {
                lock (_sync) { pending.Status = AiConfirmationStatus.Executed; }
                AiToolResult missing = AiToolResult.Fail("工具已不可用：" + pending.ToolName);
                if (confirmEntry != null)
                {
                    confirmEntry.IsBusy = false;
                    confirmEntry.CardKind = AiCardKind.Error;
                    confirmEntry.Result = missing;
                    confirmEntry.Text = missing.Message;
                    UpdateEntry(confirmEntry);
                }
                else
                {
                    AddErrorEntry(missing.Message, LastEngine, pending.ToolName);
                }
                return missing;
            }

            // Transition the SAME message slot from Confirmation -> Progress!
            if (confirmEntry != null)
            {
                confirmEntry.CardKind = AiCardKind.Progress;
                confirmEntry.IsBusy = true;
                confirmEntry.IsStopped = false;
                confirmEntry.ProgressText = pending.IsProofPairing ? "正在启动包装校验…" : ("正在执行 " + pending.ToolName + "…");
                confirmEntry.Text = confirmEntry.ProgressText;
                UpdateEntry(confirmEntry);
            }

            SetBusy(true, pending.IsProofPairing ? "正在运行包装校验…" : ("正在执行：" + pending.ToolName + "…"), LastEngine);
            try
            {
                AiToolResult result = await ExecuteConfirmedToolInSlotAsync(
                    tool,
                    pending,
                    snapshotArgs,
                    confirmEntry,
                    LastEngine,
                    ct).ConfigureAwait(false);

                lock (_sync)
                {
                    pending.Status = AiConfirmationStatus.Executed;
                }

                AppendToolResultNoteToHistory(pending.ToolName, result, true);
                return result;
            }
            finally
            {
                lock (_sync)
                {
                    if (pending.Status == AiConfirmationStatus.Approved)
                        pending.Status = AiConfirmationStatus.Executed;
                }
                SetBusy(false, "就绪", LastEngine);
            }
        }

        public bool CancelConfirmation(string confirmationId)
        {
            AiPendingConfirmation pending = null;
            AiChatEntry confirmEntry = null;

            lock (_sync)
            {
                if (string.IsNullOrEmpty(confirmationId) || !_pendingById.TryGetValue(confirmationId, out pending))
                    return false;
                if (pending.Status != AiConfirmationStatus.Pending)
                    return false;

                pending.Status = AiConfirmationStatus.Cancelled;
                _entriesById.TryGetValue(pending.EntryId, out confirmEntry);
            }

            if (confirmEntry != null)
            {
                confirmEntry.IsBusy = false;
                confirmEntry.IsStopped = true;
                confirmEntry.Text = pending.IsProofPairing
                    ? "已取消本次包装校验。"
                    : ("已取消：" + (pending.Spec != null && !string.IsNullOrEmpty(pending.Spec.Title) ? pending.Spec.Title : pending.ToolName));
                UpdateEntry(confirmEntry);
            }

            AppendToolResultNoteToHistory(pending.ToolName, AiToolResult.Fail("用户已取消执行。"), false);
            return true;
        }

        private AiPendingConfirmation CreateProofPairingPending(
            Dictionary<string, object> safeArgs,
            string toolCallId,
            IList<string> extraFiles,
            AiEngineSource engine)
        {
            string oldFile = GetArgString(safeArgs, "oldFile", "before");
            string newFile = GetArgString(safeArgs, "newFile", "after");
            string normMode = NormalizeProofMode(GetArgString(safeArgs, "mode"));
            bool alignVal = true;
            bool ocrVal = false;
            bool tmp;
            if (TryGetArgBool(safeArgs, out tmp, "autoAlign", "align")) alignVal = tmp;
            if (TryGetArgBool(safeArgs, out tmp, "useOcr", "ocr")) ocrVal = tmp;

            AiPendingConfirmation pending = new AiPendingConfirmation();
            pending.ToolName = "proof_run_compare";
            pending.TargetPluginKey = "proof";
            pending.ToolCallId = toolCallId ?? "";
            pending.Status = AiConfirmationStatus.Pending;
            pending.RequiresExplicitConfirmation = true;
            pending.IsProofPairing = true;
            pending.ProofOldFile = oldFile != null ? oldFile.Trim() : "";
            pending.ProofNewFile = newFile != null ? newFile.Trim() : "";
            pending.ProofMode = normMode;
            pending.ProofAutoAlign = alignVal;
            pending.ProofUseOcr = ocrVal;
            if (extraFiles != null && extraFiles.Count > 0)
            {
                pending.ExtraFiles = new List<string>(extraFiles);
            }

            SyncProofPendingArgsLocked(pending);

            AiChatEntry card = new AiChatEntry();
            card.Role = ChatMessageRole.Assistant;
            card.Text = "请核对新旧顺序";
            card.CardKind = AiCardKind.Confirmation;
            card.Confirmation = pending;
            card.ConfirmationId = pending.Id;
            card.SourceEngine = engine;
            card.ToolName = "proof_run_compare";
            pending.EntryId = card.Id;

            lock (_sync)
            {
                _pendingById[pending.Id] = pending;
                ClearStagedProofPairLocked();
            }

            AddEntry(card);
            return pending;
        }

        private static void SyncProofPendingArgsLocked(AiPendingConfirmation pending)
        {
            if (pending == null) return;
            string modeLabel = pending.ProofMode == "fine" ? "精细模式"
                : (pending.ProofMode == "raw" ? "原始像素" : "标准模式");
            pending.ProofConditionSummary = modeLabel
                + " · 自动对齐" + (pending.ProofAutoAlign ? "开" : "关")
                + " · OCR " + (pending.ProofUseOcr ? "开" : "关");

            Dictionary<string, object> dict = new Dictionary<string, object>();
            dict["oldFile"] = pending.ProofOldFile ?? "";
            dict["newFile"] = pending.ProofNewFile ?? "";
            dict["mode"] = pending.ProofMode ?? "standard";
            dict["autoAlign"] = pending.ProofAutoAlign;
            dict["useOcr"] = pending.ProofUseOcr;

            pending.ToolArgs = OutputPathGuard.CloneDictionary(dict);
            pending.ParameterSnapshot = OutputPathGuard.CloneDictionary(dict);

            AiConfirmationSpec spec = new AiConfirmationSpec();
            spec.Title = "请核对新旧顺序";
            spec.Summary = pending.ProofConditionSummary;
            spec.ConfirmLabel = "开始校验";
            spec.CancelLabel = "取消";
            spec.Details["旧版"] = string.IsNullOrEmpty(pending.ProofOldFile) ? "未选择" : Path.GetFileName(pending.ProofOldFile);
            spec.Details["新版"] = string.IsNullOrEmpty(pending.ProofNewFile) ? "未选择" : Path.GetFileName(pending.ProofNewFile);
            spec.Details["校验条件"] = pending.ProofConditionSummary;
            pending.Spec = spec;
        }

        private async Task<AiToolResult> ExecuteConfirmedToolInSlotAsync(
            IAiTool tool,
            AiPendingConfirmation pending,
            Dictionary<string, object> args,
            AiChatEntry slotEntry,
            AiEngineSource engine,
            CancellationToken ct)
        {
            string expectedConfId = pending.Id;
            string boundTaskId = pending.TargetTaskId;

            Action<string> progress = delegate(string msg)
            {
                if (string.IsNullOrWhiteSpace(msg) || slotEntry == null)
                    return;
                if (!string.Equals(slotEntry.ConfirmationId, expectedConfId, StringComparison.Ordinal))
                    return;
                slotEntry.ProgressText = msg;
                slotEntry.Text = msg;
                UpdateEntry(slotEntry);
            };

            AiToolResult result;
            bool stopped = false;
            try
            {
                result = await Task.Run(delegate()
                {
                    ct.ThrowIfCancellationRequested();

                    // If strictly bound to an existing live TaskId, execute ONLY on that exact session!
                    if (pending.WasBoundToExistingTask && !string.IsNullOrEmpty(boundTaskId) && ResolveTaskSession != null)
                    {
                        IToolTaskSession targetSess = ResolveTaskSession(boundTaskId);
                        if (targetSess == null)
                            return AiToolResult.Fail("原绑定任务已关闭，本次操作已失效。");
                        AiToolResult direct = targetSess.ExecuteAiCommand(pending.ToolName, args, progress, ct);
                        if (direct != null)
                        {
                            direct.TargetTaskId = targetSess.TaskId;
                            return direct;
                        }
                    }

                    if (tool == null)
                        return AiToolResult.Fail("工具不可用：" + pending.ToolName);

                    return tool.Execute(args, progress, ct);
                }, ct).ConfigureAwait(false);

                if (result == null)
                    result = AiToolResult.Fail("工具未返回有效结果。");
            }
            catch (OperationCanceledException)
            {
                stopped = true;
                result = AiToolResult.Fail("已停止当前任务。");
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                {
                    stopped = true;
                    result = AiToolResult.Fail("已停止当前任务。");
                }
                else
                {
                    result = AiToolResult.Fail("执行失败：" + ex.GetBaseException().Message);
                }
            }

            if (slotEntry != null)
            {
                slotEntry.IsBusy = false;
                slotEntry.IsStopped = stopped;
                slotEntry.Result = result;
                if (!string.IsNullOrEmpty(result.TargetTaskId))
                    slotEntry.TargetTaskId = result.TargetTaskId;
                slotEntry.Text = result.Message ?? "";
                slotEntry.ProgressText = stopped ? "已停止" : (result.Success ? "已完成" : "失败");
                slotEntry.CardKind = result.Success ? AiCardKind.Result : AiCardKind.Error;
                UpdateEntry(slotEntry);
            }

            return result;
        }

        private async Task<AiToolResult> ExecuteToolWithNewCardAsync(
            IAiTool tool,
            Dictionary<string, object> args,
            AiEngineSource engine,
            CancellationToken ct)
        {
            string friendlyLabel = GetToolDisplayLabel(tool.Name);
            string argsSummary = FormatToolArgsSummary(args);

            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Tool;
            entry.ToolName = tool.Name;
            entry.ToolArgsSummary = argsSummary;
            entry.SourceEngine = engine;
            entry.CardKind = AiCardKind.Progress;
            entry.ProgressText = "正在" + friendlyLabel + "…";
            entry.Text = entry.ProgressText;
            entry.IsBusy = true;
            AddEntry(entry);

            Action<string> progress = delegate(string msg)
            {
                if (string.IsNullOrWhiteSpace(msg))
                    return;
                entry.ProgressText = msg;
                entry.Text = msg;
                UpdateEntry(entry);
            };

            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            AiToolResult result;
            bool stopped = false;
            try
            {
                result = await Task.Run(delegate()
                {
                    return tool.Execute(args, progress, ct);
                }, ct).ConfigureAwait(false);

                if (result == null)
                    result = AiToolResult.Fail("工具未返回有效结果。");
            }
            catch (OperationCanceledException)
            {
                stopped = true;
                result = AiToolResult.Fail("已停止当前任务。");
            }
            catch (Exception ex)
            {
                result = AiToolResult.Fail("执行失败：" + ex.GetBaseException().Message);
            }
            sw.Stop();

            entry.IsBusy = false;
            entry.IsStopped = stopped;
            entry.DurationMs = sw.ElapsedMilliseconds;
            entry.Result = result;
            if (!string.IsNullOrEmpty(result.TargetTaskId))
                entry.TargetTaskId = result.TargetTaskId;
            entry.Text = result.Message ?? "";
            entry.ProgressText = stopped ? "已停止" : (result.Success ? "已完成" : "失败");
            entry.CardKind = result.Success ? AiCardKind.Result : AiCardKind.Error;
            UpdateEntry(entry);

            return result;
        }

        public static string GetToolDisplayLabel(string toolName)
        {
            if (string.IsNullOrWhiteSpace(toolName)) return "执行操作";
            string k = toolName.Trim().ToLowerInvariant();
            if (k == "ui_inspect_workspace") return "查看当前界面与状态";
            if (k == "workspace_set_theme") return "切换界面主题";
            if (k == "workspace_manage_tabs") return "管理工作区标签页";
            if (k == "workspace_open_settings_or_help") return "打开设置或帮助";
            if (k == "workspace_list_plugins") return "查询可用工具模块";
            if (k == "workspace_navigate") return "切换工具页面";
            if (k == "workspace_inspect_files") return "检查本地文件信息";
            if (k == "workspace_open_path") return "打开目标路径";
            if (k == "dieline_generate" || k == "dieline_preview") return "生成包装刀线预览";
            if (k == "dieline_update") return "更新包装刀线参数";
            if (k == "dieline_inspect") return "检查当前包装刀线与工艺";
            if (k == "dieline_recommend") return "智能推荐包装盒型";
            if (k == "dieline_autofix") return "自动修复刀线工艺警告";
            if (k == "dieline_search_boxes") return "检索盒型库";
            if (k == "dieline_export") return "导出包装刀线文件";
            if (k == "serial_configure") return "配置流水码参数";
            if (k == "serial_inspect_spec") return "检查流水码规格";
            if (k == "serial_run_export") return "导出流水码文件";
            if (k == "art_load_files") return "载入 PDF 文版";
            if (k == "art_configure") return "配置文版提取参数";
            if (k == "art_inspect_queue") return "查看文版提取队列";
            if (k == "art_run_export") return "导出文版提取结果";
            if (k == "proof_set_files") return "设置包装校验文件";
            if (k == "proof_run_compare") return "运行包装设计稿校验";
            if (k == "proof_get_result") return "获取包装校验结果";
            if (k == "packdesign_analyze_brief") return "深度分析包装设计需求";
            if (k == "packdesign_retouch_product") return "AI 精修客户产品图";
            if (k == "packdesign_optimize_and_outline") return "位图优化排版并转为曲线";
            if (k == "packdesign_inquire_brief") return "分析包装需求并拟定方案";
            if (k == "packdesign_sync_dieline") return "同步当前包装刀线";
            if (k == "packdesign_configure") return "配置包装视觉与文案";
            if (k == "packdesign_render_flat") return "渲染包装 2D 平面稿";
            if (k == "packdesign_generate_image") return "生成 AI 包装平面位图";
            return "执行 " + toolName;
        }

        /// <summary>
        /// Builds authoritative 4-stage AI-first bitmap-to-curves packaging design workflow guidance
        /// whenever the PackagingDesign plugin tools are loaded.
        /// </summary>
        public static string BuildPackagingPipelineGuidance(IList<IAiTool> tools)
        {
            if (tools == null || tools.Count == 0)
                return "";

            bool hasPackDesign = false;
            for (int i = 0; i < tools.Count; i++)
            {
                if (tools[i] != null && tools[i].Name != null
                    && tools[i].Name.StartsWith("packdesign_", StringComparison.OrdinalIgnoreCase))
                {
                    hasPackDesign = true;
                    break;
                }
            }
            if (!hasPackDesign)
                return "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【包装设计 4 阶段 AI 位图转曲硬规范（中转站生图优先 · 彻底摒弃简陋矢量占位）】");
            sb.AppendLine("1. **阶段 1 · 需求深度分析与不确定就问 (`packdesign_sync_dieline` + `packdesign_analyze_brief`)**：");
            sb.AppendLine("   - 收到包装设计指令后，先同步刀线并调用 `packdesign_analyze_brief` 全面检查：品牌/产品文案是否为占位示例、是否上传了需要精修的产品实拍图、视觉风格与色调是否明确、核心卖点/目标市场/认证标识是否齐全。");
            sb.AppendLine("   - **严格「不懂就问」澄清门禁**：当 `needs_clarification = true`（或 `packdesign_generate_image` 返回 `blocked_before_generation = true`）且用户未明确要求「按推荐方案直接做」时，必须在对话中直接抛出 2–4 条简洁、直击要害的问题等待用户确认（附 3 套差异化方案按钮），**绝对禁止跳过澄清擅自传 `force=true` 或生成占位稿**！");
            sb.AppendLine("2. **阶段 2 · 中转站生图模型精修客户产品图 + 自动透明抠底 (`packdesign_retouch_product`)**：");
            sb.AppendLine("   - 需求明确后，若检测到客户上传了产品实拍图（`has_uploaded_product_photo = true` 且 `needs_product_retouch = true`），优先调用 `packdesign_retouch_product` 通过中转站生图模型进行商业棚拍精修并自动抠除纯白杂底转为平滑透明 Alpha 通道 PNG，确保产品自然融入任意深/浅包装盒面。");
            sb.AppendLine("3. **阶段 3 · 生成商业级包装平面设计位图 (`packdesign_configure` + `packdesign_generate_image`)**：");
            sb.AppendLine("   - 先调用 `packdesign_configure`（`briefConfirmed = true`，写入完整文案、卖点、规格、认证与清晰创意提示词），随即调用 `packdesign_generate_image`（`mode = \"flat\"`）由中转站生图模型结合精修产品图与刀线比例生成商业级高清包装平面位图（自动联动 6 面协调底纹、高对比背面参数表/认证图标/圆角条码）。");
            sb.AppendLine("4. **阶段 4 · 2D 显著性/视觉分析 + 位图图形矢量化 + 100% 转曲 (`packdesign_optimize_and_outline`)**：");
            sb.AppendLine("   - 自动对位图进行 2D 8×12 显著性主体定位与内嵌文字检测（在线时结合 AI Vision 复核），避开主体与已内嵌标题；同时将品牌 Logo 与位图主图形轮廓通过 Marching Squares + 贝塞尔曲线矢量化到 `VectorizedMotifs` 图层，并将全部文字、边框、EAN-13 条码与认证图标 100% 转为真矢量 `<path>` 曲线（零 `<text>` 节点）导出 SVG + PNG。");
            return sb.ToString().TrimEnd();
        }

        private static void CollectPendingQuickOptions(
            string toolName,
            AiToolDispatchOutcome dispatch,
            List<AiQuickOption> pendingQuickOptions,
            object syncObj)
        {
            if (pendingQuickOptions == null || string.IsNullOrWhiteSpace(toolName))
                return;
            if (!toolName.StartsWith("packdesign_", StringComparison.OrdinalIgnoreCase))
                return;
            if (dispatch == null || dispatch.Result == null || dispatch.Result.Data == null)
                return;

            Dictionary<string, object> data = dispatch.Result.Data;
            bool needsClarification = false;
            TryGetArgBool(data, out needsClarification, "needs_clarification", "needsClarification");

            bool isCompletedOutput = (string.Equals(toolName, "packdesign_generate_image", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(toolName, "packdesign_optimize_and_outline", StringComparison.OrdinalIgnoreCase))
                && dispatch.Result.Success
                && !needsClarification
                && ((dispatch.Result.PreviewPaths != null && dispatch.Result.PreviewPaths.Count > 0)
                    || data.ContainsKey("curved_svg_path"));
            if (isCompletedOutput)
            {
                lock (syncObj)
                {
                    pendingQuickOptions.Clear();
                }
                return;
            }

            List<AiQuickOption> extracted = ExtractQuickOptionsFromPackData(data, needsClarification);
            if (extracted.Count > 0)
            {
                lock (syncObj)
                {
                    pendingQuickOptions.Clear();
                    for (int i = 0; i < extracted.Count && i < 4; i++)
                        pendingQuickOptions.Add(extracted[i]);
                }
            }
        }

        private static List<AiQuickOption> ExtractQuickOptionsFromPackData(
            Dictionary<string, object> data,
            bool needsClarification)
        {
            List<AiQuickOption> options = new List<AiQuickOption>();
            if (data == null)
                return options;

            object rawOptions = null;
            foreach (KeyValuePair<string, object> kv in data)
            {
                if (string.Equals(kv.Key, "design_options", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(kv.Key, "designOptions", StringComparison.OrdinalIgnoreCase))
                {
                    rawOptions = kv.Value;
                    break;
                }
            }

            bool hasPrimary = false;
            if (rawOptions != null && !(rawOptions is string))
            {
                System.Collections.IEnumerable seq = rawOptions as System.Collections.IEnumerable;
                if (seq != null)
                {
                    foreach (object item in seq)
                    {
                        if (options.Count >= 3)
                            break;
                        AiQuickOption parsed = ParseQuickOptionItem(item);
                        if (parsed != null)
                        {
                            if (parsed.IsPrimary)
                                hasPrimary = true;
                            options.Add(parsed);
                        }
                    }
                }
            }

            if (options.Count > 0)
            {
                if (options.Count < 4)
                {
                    AiQuickOption directOpt = new AiQuickOption();
                    directOpt.Label = "按推荐方案直接 AI 生成";
                    directOpt.ReplyText = "请按推荐方案（briefConfirmed=true）完成包装参数配置，并直接调用 AI 生成主封面与刀线合版效果图。";
                    directOpt.Detail = "采用推荐的创意方向，立即配置并调用图像引擎生成主封面与 CAD 精准合版";
                    directOpt.IsPrimary = !hasPrimary;
                    options.Add(directOpt);
                }
                return options;
            }

            if (needsClarification)
            {
                AiQuickOption optA = new AiQuickOption();
                optA.Label = "方案A · 极致纯色留白";
                optA.ReplyText = "我选择「方案A · 极致纯色留白」（textureMode=pure_flat，layoutDirection=minimal_frameless，briefConfirmed=true），大面积纯净无纹留白突出主体，请帮我配置并生成效果图。";
                optA.Detail = "大面积纯净留白，无暗纹无边框，突出产品主体与克制排版";
                optA.IsPrimary = false;
                options.Add(optA);

                AiQuickOption optB = new AiQuickOption();
                optB.Label = "方案B · 跨面撞色海报";
                optB.ReplyText = "我选择「方案B · 跨面撞色海报」（textureMode=pure_flat，layoutDirection=color_block_360，briefConfirmed=true），强识别度现代色块与卖点层级，请帮我配置并生成效果图。";
                optB.Detail = "现代撞色色块与高冲击力卖点构图，适合货架与电商展示";
                optB.IsPrimary = false;
                options.Add(optB);

                AiQuickOption optC = new AiQuickOption();
                optC.Label = "方案C · 高定材质暗纹";
                optC.ReplyText = "我选择「方案C · 高定材质暗纹」（textureMode=craft_pattern，layoutDirection=luxury_plaque，briefConfirmed=true），搭配克制工艺暗纹与礼盒铭牌构图，请帮我配置并生成效果图。";
                optC.Detail = "克制触感纸感/暗纹与礼盒铭牌结构，适合精品礼盒定位";
                optC.IsPrimary = false;
                options.Add(optC);

                AiQuickOption optDirect = new AiQuickOption();
                optDirect.Label = "按推荐方案直接 AI 生成";
                optDirect.ReplyText = "请按最适合当前产品与行业的推荐方案（briefConfirmed=true）完成配置，并直接调用 AI 生成主封面与刀线合版效果图。";
                optDirect.Detail = "跳过细节追问，直接采用推荐方向生成主视觉与刀线合版";
                optDirect.IsPrimary = true;
                options.Add(optDirect);
            }

            return options;
        }

        private static AiQuickOption ParseQuickOptionItem(object item)
        {
            if (item == null)
                return null;

            string label = ReadOptionFieldString(item, "label", "title", "name");
            string subtitle = ReadOptionFieldString(item, "subtitle", "summary", "description");
            string promptSnippet = ReadOptionFieldString(item, "promptSnippet", "prompt_snippet");
            string textureMode = ReadOptionFieldString(item, "textureMode", "texture_mode");
            string layoutDirection = ReadOptionFieldString(item, "layoutDirection", "layout_direction");
            string replyText = ReadOptionFieldString(item, "replyText", "reply_text");
            string detail = ReadOptionFieldString(item, "detail");
            bool isPrimary = ReadOptionFieldBool(item, "isPrimary", "is_primary");

            if (string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(replyText))
                return null;

            if (string.IsNullOrWhiteSpace(label))
                label = replyText.Trim();
            else
                label = label.Trim();

            if (label.Length > 34)
                label = label.Substring(0, 32).Trim() + "…";

            if (string.IsNullOrWhiteSpace(replyText))
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("我选择「").Append(label).Append("」方案");
                if (!string.IsNullOrWhiteSpace(subtitle))
                    sb.Append("（").Append(subtitle.Trim()).Append("）");
                sb.Append("。请按该方向配置包装参数（briefConfirmed=true");
                if (!string.IsNullOrWhiteSpace(textureMode))
                    sb.Append("，textureMode=").Append(textureMode.Trim());
                if (!string.IsNullOrWhiteSpace(layoutDirection))
                    sb.Append("，layoutDirection=").Append(layoutDirection.Trim());
                sb.Append("）");
                if (!string.IsNullOrWhiteSpace(promptSnippet))
                    sb.Append("，创意提示：").Append(promptSnippet.Trim());
                sb.Append("，并立即为我生成包装效果图。");
                replyText = sb.ToString();
            }
            else
            {
                replyText = replyText.Trim();
            }

            if (string.IsNullOrWhiteSpace(detail))
            {
                if (!string.IsNullOrWhiteSpace(subtitle) && !string.IsNullOrWhiteSpace(promptSnippet))
                    detail = subtitle.Trim() + "\n" + promptSnippet.Trim();
                else if (!string.IsNullOrWhiteSpace(subtitle))
                    detail = subtitle.Trim();
                else if (!string.IsNullOrWhiteSpace(promptSnippet))
                    detail = promptSnippet.Trim();
                else
                    detail = replyText;
            }
            else
            {
                detail = detail.Trim();
            }

            AiQuickOption opt = new AiQuickOption();
            opt.Label = label;
            opt.ReplyText = replyText;
            opt.Detail = detail;
            opt.IsPrimary = isPrimary;
            return opt;
        }

        private static object ReadOptionFieldRaw(object item, params string[] keys)
        {
            if (item == null || keys == null || keys.Length == 0)
                return null;

            System.Collections.IDictionary dict = item as System.Collections.IDictionary;
            if (dict != null)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    string target = keys[i];
                    foreach (System.Collections.DictionaryEntry de in dict)
                    {
                        string k = de.Key != null ? de.Key.ToString() : "";
                        if (string.Equals(k, target, StringComparison.OrdinalIgnoreCase) && de.Value != null)
                            return de.Value;
                    }
                }
                return null;
            }

            Type t = item.GetType();
            for (int i = 0; i < keys.Length; i++)
            {
                System.Reflection.PropertyInfo prop = t.GetProperty(
                    keys[i],
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);
                if (prop != null && prop.CanRead)
                {
                    try
                    {
                        object v = prop.GetValue(item, null);
                        if (v != null)
                            return v;
                    }
                    catch
                    {
                    }
                }
            }
            return null;
        }

        private static string ReadOptionFieldString(object item, params string[] keys)
        {
            object raw = ReadOptionFieldRaw(item, keys);
            if (raw == null)
                return "";
            return Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool ReadOptionFieldBool(object item, params string[] keys)
        {
            object raw = ReadOptionFieldRaw(item, keys);
            if (raw == null)
                return false;
            bool b;
            return OutputPathGuard.TryConvertBool(raw, out b) && b;
        }

        private static string FormatToolArgsSummary(Dictionary<string, object> args)
        {
            if (args == null || args.Count == 0)
                return "";
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, object> kv in args)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Key.StartsWith("_"))
                    continue;
                if (kv.Value == null)
                    continue;
                string vStr = kv.Value is string[]
                    ? string.Join(", ", (string[])kv.Value)
                    : Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                if (string.IsNullOrWhiteSpace(vStr))
                    continue;
                if (vStr.Length > 40)
                    vStr = vStr.Substring(0, 38) + "…";
                parts.Add(kv.Key + "=" + vStr);
                if (parts.Count >= 6)
                    break;
            }
            return string.Join(" · ", parts.ToArray());
        }

        private static bool IsActiveDielineTargetedTool(string toolName)
        {
            if (string.IsNullOrWhiteSpace(toolName))
                return false;
            string k = toolName.Trim().ToLowerInvariant();
            return k == "dieline_update"
                || k == "dieline_export"
                || k == "dieline_inspect"
                || k == "dieline_autofix";
        }

        private void TrimConversationHistoryLocked(int maxUserTurns)
        {
            TrimHistoryList(_conversationHistory, maxUserTurns);
        }

        private static void TrimHistoryList(List<Dictionary<string, object>> history, int maxUserTurns)
        {
            if (history == null || history.Count <= 3 || maxUserTurns <= 0)
                return;

            // Keep index 0 if it is the system message; count user turns from startIdx onward without splitting tool pairs.
            int startIdx = 0;
            object firstRole;
            if (history[0] != null && history[0].TryGetValue("role", out firstRole)
                && string.Equals(firstRole as string, "system", StringComparison.OrdinalIgnoreCase))
            {
                startIdx = 1;
            }

            int userStarts = 0;
            int keepFrom = startIdx;
            for (int i = history.Count - 1; i >= startIdx; i--)
            {
                object roleObj;
                if (history[i] != null && history[i].TryGetValue("role", out roleObj)
                    && string.Equals(roleObj as string, "user", StringComparison.OrdinalIgnoreCase))
                {
                    userStarts++;
                    if (userStarts == maxUserTurns)
                    {
                        keepFrom = i;
                        break;
                    }
                }
            }

            if (keepFrom > startIdx)
            {
                history.RemoveRange(startIdx, keepFrom - startIdx);
            }
        }

        private static void CompactStoredMultimodalImages(List<Dictionary<string, object>> history)
        {
            if (history == null || history.Count == 0)
                return;
            for (int i = 0; i < history.Count; i++)
            {
                Dictionary<string, object> msg = history[i];
                if (msg == null) continue;
                object contentObj;
                if (!msg.TryGetValue("content", out contentObj) || contentObj == null || contentObj is string)
                    continue;
                System.Collections.IList parts = contentObj as System.Collections.IList;
                if (parts == null)
                    continue;

                StringBuilder sb = new StringBuilder();
                int imageCount = 0;
                for (int p = 0; p < parts.Count; p++)
                {
                    Dictionary<string, object> part = parts[p] as Dictionary<string, object>;
                    if (part == null) continue;
                    object typeObj;
                    string pType = part.TryGetValue("type", out typeObj) && typeObj != null ? typeObj.ToString() : "";
                    if (string.Equals(pType, "text", StringComparison.OrdinalIgnoreCase))
                    {
                        object tObj;
                        if (part.TryGetValue("text", out tObj) && tObj != null)
                        {
                            if (sb.Length > 0) sb.AppendLine();
                            sb.Append(tObj.ToString());
                        }
                    }
                    else if (string.Equals(pType, "image_url", StringComparison.OrdinalIgnoreCase))
                    {
                        imageCount++;
                    }
                }
                if (imageCount > 0)
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append("[历史轮次已附带 ").Append(imageCount).Append(" 张图片]");
                    msg["content"] = sb.ToString();
                }
            }
        }

        private static List<KeyValuePair<string, string>> LoadAttachedVisionImages(IList<AiAttachment> attachments)
        {
            List<KeyValuePair<string, string>> images = new List<KeyValuePair<string, string>>();
            if (attachments == null || attachments.Count == 0)
                return images;

            for (int i = 0; i < attachments.Count && images.Count < 3; i++)
            {
                AiAttachment att = attachments[i];
                if (att == null || att.IsDirectory || string.IsNullOrWhiteSpace(att.Path) || !File.Exists(att.Path))
                    continue;

                string ext = (att.Extension ?? Path.GetExtension(att.Path) ?? "").ToLowerInvariant();
                string mime = "";
                if (ext == ".png") mime = "image/png";
                else if (ext == ".jpg" || ext == ".jpeg") mime = "image/jpeg";
                else if (ext == ".webp") mime = "image/webp";
                else if (ext == ".bmp") mime = "image/bmp";
                else continue;

                try
                {
                    FileInfo fi = new FileInfo(att.Path);
                    if (fi.Length <= 0 || fi.Length > 6 * 1024 * 1024)
                        continue;
                    byte[] bytes = File.ReadAllBytes(att.Path);
                    images.Add(new KeyValuePair<string, string>(mime, Convert.ToBase64String(bytes)));
                }
                catch
                {
                }
            }
            return images;
        }

        private void ClearStagedProofPairLocked()
        {
            _stagedProofOldFile = "";
            _stagedProofNewFile = "";
            _stagedProofMode = "standard";
            _stagedProofAutoAlign = null;
            _stagedProofUseOcr = null;
        }

        private void AppendToolResultNoteToHistory(string toolName, AiToolResult result, bool approved)
        {
            lock (_sync)
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "assistant";
                string raw;
                if (!approved)
                    raw = "用户已取消执行工具 " + toolName + "。";
                else if (result != null && result.Success)
                    raw = "工具 " + toolName + " 已执行成功：" + (result.Message ?? "");
                else
                    raw = "工具 " + toolName + " 执行失败：" + (result != null ? (result.Message ?? "") : "");
                msg["content"] = _aliasMap.RedactText(raw);
                _conversationHistory.Add(msg);
            }
        }

        private static bool IsSampleToken(string v)
        {
            return string.Equals((v ?? "").Trim(), "sample", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeProofMode(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "fine" || m == "strict" || m == "1" || m == "精细") return "fine";
            if (m == "raw" || m == "2" || m == "原始" || m == "原始像素") return "raw";
            return "standard";
        }

        private static string GetArgString(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null) return null;
            for (int i = 0; i < keys.Length; i++)
            {
                object val;
                if (args.TryGetValue(keys[i], out val) && val != null)
                    return Convert.ToString(val, CultureInfo.InvariantCulture);
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                        return Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                }
            }
            return null;
        }

        private static bool TryGetArgBool(Dictionary<string, object> args, out bool value, params string[] keys)
        {
            value = false;
            if (args == null || keys == null) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                object val = null;
                bool found = args.TryGetValue(keys[i], out val);
                if (!found)
                {
                    foreach (KeyValuePair<string, object> kv in args)
                    {
                        if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase))
                        {
                            val = kv.Value;
                            found = true;
                            break;
                        }
                    }
                }
                if (found && val != null && OutputPathGuard.TryConvertBool(val, out value))
                    return true;
            }
            return false;
        }

        private static AiConfirmationSpec BuildFallbackConfirmationSpec(IAiTool tool, Dictionary<string, object> args)
        {
            AiConfirmationSpec spec = new AiConfirmationSpec();
            spec.Title = "确认执行：" + tool.Name;
            spec.Summary = tool.Description ?? ("即将执行写入操作 " + tool.Name);
            spec.ConfirmLabel = "确认执行";
            spec.CancelLabel = "取消";
            spec.Details = new Dictionary<string, string>();
            if (args != null)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (kv.Key != null && kv.Key.StartsWith("_"))
                        continue;
                    spec.Details[kv.Key] = kv.Value != null ? kv.Value.ToString() : "";
                }
            }
            return spec;
        }

        private IList<PluginDescriptor> GetPluginDescriptors()
        {
            List<PluginDescriptor> list = new List<PluginDescriptor>();
            if (_pluginManager == null || _pluginManager.Plugins == null)
                return list;
            for (int i = 0; i < _pluginManager.Plugins.Count; i++)
            {
                IToolPlugin p = _pluginManager.Plugins[i];
                if (p != null && p.Descriptor != null)
                    list.Add(p.Descriptor);
            }
            return list;
        }

        private static List<AiAttachment> BuildAttachments(IList<string> paths)
        {
            List<AiAttachment> list = new List<AiAttachment>();
            if (paths == null)
                return list;
            for (int i = 0; i < paths.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(paths[i]))
                    list.Add(AiAttachment.FromPath(paths[i]));
            }
            return list;
        }

        private void TryRecordRecentPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _settings == null)
                return;
            try
            {
                _settings.AddRecentPrompt(prompt, 10);
            }
            catch
            {
                // Non-critical.
            }
        }

        private void AddStoppedEntry(string message, AiEngineSource engine)
        {
            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Assistant;
            entry.Text = message ?? "已停止当前任务。";
            entry.CardKind = AiCardKind.Error;
            entry.SourceEngine = engine;
            entry.IsBusy = false;
            entry.IsStopped = true;
            AddEntry(entry);
        }

        private void AddRetryableErrorEntry(
            string message,
            AiEngineSource engine,
            string retryPrompt,
            IList<string> retryAttachments,
            bool showSettings)
        {
            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Assistant;
            entry.Text = message ?? "";
            entry.CardKind = AiCardKind.Error;
            entry.SourceEngine = engine;
            entry.IsBusy = false;
            entry.IsRetryable = !string.IsNullOrWhiteSpace(retryPrompt) || (retryAttachments != null && retryAttachments.Count > 0);
            entry.RetryPrompt = retryPrompt ?? "";
            entry.RetryAttachments = retryAttachments != null ? new List<string>(retryAttachments) : new List<string>();
            entry.ShowSettingsAction = showSettings;
            AddEntry(entry);
        }

        private void AddErrorEntry(string message, AiEngineSource engine)
        {
            AddErrorEntry(message, engine, "");
        }

        private void AddErrorEntry(string message, AiEngineSource engine, string toolName)
        {
            AiChatEntry entry = new AiChatEntry();
            entry.Role = ChatMessageRole.Assistant;
            entry.Text = message ?? "";
            entry.CardKind = AiCardKind.Error;
            entry.SourceEngine = engine;
            entry.ToolName = toolName ?? "";
            entry.IsBusy = false;
            AddEntry(entry);
        }

        private void AddEntry(AiChatEntry entry)
        {
            lock (_sync)
            {
                _entries.Add(entry);
                _entriesById[entry.Id] = entry;
            }

            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.EntryAdded;
            update.Entry = entry;
            update.IsBusy = IsBusy;
            update.SourceEngine = entry.SourceEngine;
            update.TargetTaskId = entry.TargetTaskId ?? "";
            update.ConfirmationId = entry.ConfirmationId ?? "";
            RaiseUpdate(update);
        }

        private void UpdateEntry(AiChatEntry entry)
        {
            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.EntryUpdated;
            update.Entry = entry;
            update.IsBusy = IsBusy;
            update.SourceEngine = entry.SourceEngine;
            update.TargetTaskId = entry.TargetTaskId ?? "";
            update.ConfirmationId = entry.ConfirmationId ?? "";
            RaiseUpdate(update);
        }

        private void RaiseStreamingUpdate(AiChatEntry entry)
        {
            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.StreamingUpdated;
            update.Entry = entry;
            update.IsBusy = IsBusy;
            update.StatusText = entry != null ? (entry.LiveStatusText ?? "") : "";
            update.SourceEngine = entry != null ? entry.SourceEngine : LastEngine;
            update.TargetTaskId = entry != null ? (entry.TargetTaskId ?? "") : "";
            update.ConfirmationId = entry != null ? (entry.ConfirmationId ?? "") : "";
            RaiseUpdate(update);
        }

        // ==================== Persistent Conversation Snapshot Export / Restore ====================

        public AiSavedConversation ExportConversationSnapshot(string conversationId, string existingTitle, string existingCreatedUtc)
        {
            AiSavedConversation saved = new AiSavedConversation();
            saved.Id = string.IsNullOrWhiteSpace(conversationId) ? Guid.NewGuid().ToString("N") : conversationId.Trim();
            saved.Title = string.IsNullOrWhiteSpace(existingTitle) ? "新对话" : existingTitle.Trim();
            if (!string.IsNullOrWhiteSpace(existingCreatedUtc))
                saved.CreatedUtc = existingCreatedUtc;
            saved.UpdatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            lock (_sync)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    AiChatEntry e = _entries[i];
                    if (e == null) continue;
                    if (e.CardKind == AiCardKind.ToolTrace) continue;

                    if (e.Role == ChatMessageRole.User)
                    {
                        AiSavedTurn ut = new AiSavedTurn();
                        ut.Id = e.Id ?? Guid.NewGuid().ToString("N");
                        ut.Role = "user";
                        ut.UserText = e.Text ?? "";
                        ut.TimestampUtc = e.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                        if (e.Attachments != null)
                        {
                            for (int a = 0; a < e.Attachments.Count; a++)
                            {
                                if (e.Attachments[a] != null && !string.IsNullOrWhiteSpace(e.Attachments[a].DisplayName))
                                    ut.AttachmentNames.Add(e.Attachments[a].DisplayName);
                            }
                        }
                        saved.Turns.Add(ut);
                        continue;
                    }

                    // Skip transient empty or pending confirmation-only entries
                    if (e.CardKind == AiCardKind.Confirmation || e.CardKind == AiCardKind.Choice)
                        continue;
                    if (e.CardKind == AiCardKind.Progress && e.IsBusy)
                        continue;

                    if (e.Role == ChatMessageRole.Tool && (e.CardKind == AiCardKind.Result || e.CardKind == AiCardKind.Error))
                    {
                        AiSavedStep st = new AiSavedStep
                        {
                            ToolName = e.ToolName ?? "",
                            Label = !string.IsNullOrWhiteSpace(e.ToolName) ? GetToolDisplayLabel(e.ToolName) : "执行操作",
                            ArgsSummary = e.ToolArgsSummary ?? "",
                            Summary = e.Result != null && !string.IsNullOrEmpty(e.Result.Message) ? e.Result.Message : (e.Text ?? ""),
                            Success = e.CardKind != AiCardKind.Error && (e.Result == null || e.Result.Success),
                            DurationMs = e.DurationMs,
                            OutputFolder = e.Result != null ? (e.Result.OutputFolder ?? "") : "",
                            ReportPath = e.Result != null ? (e.Result.ReportPath ?? "") : "",
                            NavigateKey = e.Result != null ? (e.Result.NavigateKey ?? "") : "",
                            TargetTaskId = !string.IsNullOrEmpty(e.TargetTaskId) ? e.TargetTaskId : (e.Result != null ? (e.Result.TargetTaskId ?? "") : "")
                        };
                        if (e.Result != null && e.Result.PreviewPaths != null && e.Result.PreviewPaths.Count > 0)
                            st.ScreenshotPath = e.Result.PreviewPaths[0] ?? "";

                        // Attach to previous assistant turn if available, otherwise emit an assistant turn
                        if (saved.Turns.Count > 0 && saved.Turns[saved.Turns.Count - 1].Role == "assistant")
                        {
                            saved.Turns[saved.Turns.Count - 1].Steps.Add(st);
                        }
                        else
                        {
                            AiSavedTurn at = new AiSavedTurn();
                            at.Id = e.Id ?? Guid.NewGuid().ToString("N");
                            at.Role = "assistant";
                            at.TimestampUtc = e.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                            at.Steps.Add(st);
                            at.IsError = !st.Success;
                            saved.Turns.Add(at);
                        }
                        continue;
                    }

                    // Standard / Live Assistant Entry
                    bool hasAny = !string.IsNullOrWhiteSpace(e.Text)
                        || !string.IsNullOrWhiteSpace(e.ThinkingContent)
                        || (e.OperationSteps != null && e.OperationSteps.Count > 0);
                    if (!hasAny) continue;

                    AiSavedTurn turn = new AiSavedTurn();
                    turn.Id = e.Id ?? Guid.NewGuid().ToString("N");
                    turn.Role = "assistant";
                    turn.ThinkingContent = e.ThinkingContent ?? "";
                    turn.ThinkingDurationMs = e.ThinkingDurationMs;
                    turn.ReplyMarkdown = e.Text ?? "";
                    turn.IsError = e.CardKind == AiCardKind.Error;
                    turn.NavigateKey = !string.IsNullOrEmpty(e.NavigateKey) ? e.NavigateKey : (e.Result != null ? (e.Result.NavigateKey ?? "") : "");
                    turn.TargetTaskId = !string.IsNullOrEmpty(e.TargetTaskId) ? e.TargetTaskId : (e.Result != null ? (e.Result.TargetTaskId ?? "") : "");
                    turn.OutputFolder = !string.IsNullOrEmpty(e.OutputFolder) ? e.OutputFolder : (e.Result != null ? (e.Result.OutputFolder ?? "") : "");
                    turn.ReportPath = !string.IsNullOrEmpty(e.ReportPath) ? e.ReportPath : (e.Result != null ? (e.Result.ReportPath ?? "") : "");
                    turn.TimestampUtc = e.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

                    if (e.PreviewPaths != null && e.PreviewPaths.Count > 0)
                        turn.PreviewPaths.AddRange(e.PreviewPaths);
                    else if (e.Result != null && e.Result.PreviewPaths != null && e.Result.PreviewPaths.Count > 0)
                        turn.PreviewPaths.AddRange(e.Result.PreviewPaths);

                    if (e.OperationSteps != null)
                    {
                        for (int s = 0; s < e.OperationSteps.Count; s++)
                        {
                            AiOperationStep op = e.OperationSteps[s];
                            if (op == null) continue;
                            turn.Steps.Add(new AiSavedStep
                            {
                                ToolName = op.ToolName ?? "",
                                Label = !string.IsNullOrWhiteSpace(op.DisplayLabel) ? op.DisplayLabel : GetToolDisplayLabel(op.ToolName),
                                ArgsSummary = op.ArgsSummary ?? "",
                                Summary = op.ResultSummary ?? "",
                                Success = !op.IsError,
                                DurationMs = op.DurationMs,
                                ScreenshotPath = op.ThumbnailPath ?? "",
                                OutputFolder = op.OutputFolder ?? "",
                                ReportPath = op.ReportPath ?? "",
                                NavigateKey = op.NavigateKey ?? "",
                                TargetTaskId = op.TargetTaskId ?? ""
                            });
                        }
                    }

                    saved.Turns.Add(turn);
                }

                // Persist clean multi-turn user/assistant ApiHistory pairs (skip system prompt & raw tool_calls)
                for (int i = 0; i < _conversationHistory.Count; i++)
                {
                    Dictionary<string, object> msg = _conversationHistory[i];
                    if (msg == null) continue;
                    object roleObj;
                    if (!msg.TryGetValue("role", out roleObj) || roleObj == null) continue;
                    string role = roleObj.ToString().Trim().ToLowerInvariant();
                    if (role != "user" && role != "assistant") continue;
                    if (msg.ContainsKey("tool_calls")) continue;

                    object contentObj;
                    if (!msg.TryGetValue("content", out contentObj) || contentObj == null) continue;
                    string text = ExtractPlainHistoryContent(contentObj);
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    saved.ApiHistory.Add(new AiSavedApiMessage(role, text));
                }

                // Fallback: if conversation had offline turns (no online _conversationHistory), synthesize ApiHistory from Turns!
                if (saved.ApiHistory.Count == 0 && saved.Turns.Count > 0)
                {
                    for (int i = 0; i < saved.Turns.Count; i++)
                    {
                        AiSavedTurn t = saved.Turns[i];
                        if (t == null) continue;
                        if (t.Role == "user" && !string.IsNullOrWhiteSpace(t.UserText))
                            saved.ApiHistory.Add(new AiSavedApiMessage("user", t.UserText));
                        else if (t.Role == "assistant" && !string.IsNullOrWhiteSpace(t.ReplyMarkdown))
                            saved.ApiHistory.Add(new AiSavedApiMessage("assistant", t.ReplyMarkdown));
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(saved.Title) || saved.Title == "新对话")
            {
                for (int i = 0; i < saved.Turns.Count; i++)
                {
                    if (saved.Turns[i].Role == "user" && !string.IsNullOrWhiteSpace(saved.Turns[i].UserText))
                    {
                        saved.Title = AiConversationStore.GenerateTitle(saved.Turns[i].UserText);
                        break;
                    }
                }
            }

            return saved;
        }

        public void RestoreConversationSnapshot(AiSavedConversation saved)
        {
            lock (_sync)
            {
                _entries.Clear();
                _entriesById.Clear();
                _pendingById.Clear();
                _conversationHistory.Clear();
                _aliasMap.Clear();
                _isBusy = false;
                _lastPrivacyDisclosure = "";
                ClearStagedProofPairLocked();

                if (saved != null)
                {
                    if (saved.Turns != null)
                    {
                        string lastUserPrompt = "";
                        for (int i = 0; i < saved.Turns.Count; i++)
                        {
                            AiSavedTurn t = saved.Turns[i];
                            if (t == null) continue;

                            AiChatEntry entry = new AiChatEntry();
                            entry.Id = !string.IsNullOrWhiteSpace(t.Id) ? t.Id : Guid.NewGuid().ToString("N");
                            DateTime parsedTs;
                            if (!string.IsNullOrWhiteSpace(t.TimestampUtc)
                                && DateTime.TryParse(t.TimestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsedTs))
                            {
                                entry.Timestamp = parsedTs.ToLocalTime();
                            }

                            if (string.Equals(t.Role, "user", StringComparison.OrdinalIgnoreCase))
                            {
                                entry.Role = ChatMessageRole.User;
                                entry.CardKind = AiCardKind.None;
                                entry.Text = t.UserText ?? "";
                                lastUserPrompt = entry.Text;
                                if (t.AttachmentNames != null)
                                {
                                    for (int a = 0; a < t.AttachmentNames.Count; a++)
                                    {
                                        if (!string.IsNullOrWhiteSpace(t.AttachmentNames[a]))
                                        {
                                            entry.Attachments.Add(new AiAttachment
                                            {
                                                DisplayName = t.AttachmentNames[a],
                                                Path = t.AttachmentNames[a]
                                            });
                                        }
                                    }
                                }
                            }
                            else
                            {
                                entry.Role = ChatMessageRole.Assistant;
                                entry.CardKind = t.IsError ? AiCardKind.Error : AiCardKind.None;
                                entry.Text = t.ReplyMarkdown ?? "";
                                entry.ThinkingContent = t.ThinkingContent ?? "";
                                entry.ThinkingDurationMs = t.ThinkingDurationMs;
                                entry.IsThinkingLive = false;
                                entry.IsStreaming = false;
                                entry.SourceEngine = AiEngineSource.Online;
                                entry.SourceUserPrompt = lastUserPrompt;
                                entry.NavigateKey = t.NavigateKey ?? "";
                                entry.TargetTaskId = t.TargetTaskId ?? "";
                                entry.OutputFolder = t.OutputFolder ?? "";
                                entry.ReportPath = t.ReportPath ?? "";
                                if (t.PreviewPaths != null && t.PreviewPaths.Count > 0)
                                    entry.PreviewPaths.AddRange(t.PreviewPaths);

                                if (t.Steps != null)
                                {
                                    for (int s = 0; s < t.Steps.Count; s++)
                                    {
                                        AiSavedStep st = t.Steps[s];
                                        if (st == null) continue;
                                        entry.OperationSteps.Add(new AiOperationStep
                                        {
                                            ToolName = st.ToolName ?? "",
                                            DisplayLabel = !string.IsNullOrWhiteSpace(st.Label) ? st.Label : GetToolDisplayLabel(st.ToolName),
                                            ArgsSummary = st.ArgsSummary ?? "",
                                            ResultSummary = st.Summary ?? "",
                                            IsRunning = false,
                                            IsSuccess = st.Success,
                                            IsError = !st.Success,
                                            DurationMs = st.DurationMs,
                                            ThumbnailPath = st.ScreenshotPath ?? "",
                                            OutputFolder = st.OutputFolder ?? "",
                                            ReportPath = st.ReportPath ?? "",
                                            NavigateKey = st.NavigateKey ?? "",
                                            TargetTaskId = st.TargetTaskId ?? ""
                                        });
                                    }
                                }
                            }

                            _entries.Add(entry);
                            _entriesById[entry.Id] = entry;
                        }
                    }

                    if (saved.ApiHistory != null)
                    {
                        for (int i = 0; i < saved.ApiHistory.Count; i++)
                        {
                            AiSavedApiMessage m = saved.ApiHistory[i];
                            if (m == null || string.IsNullOrWhiteSpace(m.Role) || string.IsNullOrWhiteSpace(m.Content))
                                continue;
                            string role = m.Role.Trim().ToLowerInvariant();
                            if (role != "user" && role != "assistant")
                                continue;
                            Dictionary<string, object> dict = new Dictionary<string, object>();
                            dict["role"] = role;
                            dict["content"] = m.Content;
                            _conversationHistory.Add(dict);
                        }
                    }
                }
            }

            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.ConversationRestored;
            update.IsBusy = false;
            update.SourceEngine = LastEngine;
            RaiseUpdate(update);
        }

        private static string ExtractPlainHistoryContent(object contentObj)
        {
            if (contentObj == null) return "";
            if (contentObj is string) return (string)contentObj;
            System.Collections.IList parts = contentObj as System.Collections.IList;
            if (parts != null)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                {
                    Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                    object textObj;
                    if (part != null && part.TryGetValue("text", out textObj) && textObj != null)
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(textObj.ToString());
                    }
                }
                return sb.ToString();
            }
            return contentObj.ToString();
        }

        private void SetBusy(bool busy, string statusText, AiEngineSource engine)
        {
            lock (_sync)
            {
                _isBusy = busy;
            }

            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.BusyChanged;
            update.IsBusy = busy;
            update.StatusText = statusText ?? "";
            update.SourceEngine = engine;
            RaiseUpdate(update);
        }

        private void RaiseStatus(string statusText, AiEngineSource engine)
        {
            AiTurnUpdate update = new AiTurnUpdate();
            update.Kind = AiTurnUpdateKind.StatusChanged;
            update.IsBusy = IsBusy;
            update.StatusText = statusText ?? "";
            update.SourceEngine = engine;
            RaiseUpdate(update);
        }

        private void RaiseUpdate(AiTurnUpdate update)
        {
            Action<AiTurnUpdate> handler = Updated;
            if (handler != null)
            {
                handler(update);
            }
        }
    }
}
