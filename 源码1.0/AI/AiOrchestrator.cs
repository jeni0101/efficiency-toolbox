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
            return _offlineRouter.Route(trimmed, attachments);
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
                    AiRoutePlan offlineCheck = _offlineRouter.Route(trimmed, attachments);
                    if (offlineCheck.Matched)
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

                        await RunOfflinePlanAsync(offlineCheck, ct).ConfigureAwait(false);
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
                    AiRoutePlan plan = _offlineRouter.Route(trimmed, attachments);
                    await RunOfflinePlanAsync(plan, ct).ConfigureAwait(false);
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

            string systemPrompt = OpenAiClient.BuildSystemPrompt(plugins, attachments, _aliasMap, liveWorkspaceContext);

            // Read user-attached image files (PNG/JPG/WEBP/BMP) for multimodal vision if present
            List<KeyValuePair<string, string>> attachedImages = LoadAttachedVisionImages(attachments);

            List<Dictionary<string, object>> historySnapshot;
            lock (_sync)
            {
                Dictionary<string, object> sysMsg = new Dictionary<string, object>();
                sysMsg["role"] = "system";
                sysMsg["content"] = systemPrompt;

                if (_conversationHistory.Count == 0)
                {
                    _conversationHistory.Add(sysMsg);
                }
                else
                {
                    Dictionary<string, object> first = _conversationHistory[0];
                    object roleObj;
                    if (first.TryGetValue("role", out roleObj) && string.Equals(roleObj as string, "system", StringComparison.OrdinalIgnoreCase))
                        _conversationHistory[0] = sysMsg;
                    else
                        _conversationHistory.Insert(0, sysMsg);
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
                _conversationHistory.Add(userMsg);

                TrimConversationHistoryLocked(MaxHistoryTurnsToSend);
                historySnapshot = _conversationHistory;
            }

            IList<IAiTool> tools = GetAllAvailableTools();
            string apiKey = "";
            try { apiKey = _settings.GetApiKey(); } catch { apiKey = ""; }

            object streamSync = new object();
            System.Diagnostics.Stopwatch thinkSw = new System.Diagnostics.Stopwatch();
            long accumulatedThinkMs = 0;
            StringBuilder liveThinkSb = new StringBuilder();
            StringBuilder liveTextSb = new StringBuilder();
            bool clearTextOnNextContent = false;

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
                delegate(AiToolCall call, CancellationToken token)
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
                    return DispatchToolAsync(call.Name, call.Arguments, call.Id, AiEngineSource.Online, liveEntry, token);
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
            }

            if (res != null)
                res.PrivacyDisclosure = disclosure;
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

        private async Task RunOfflinePlanAsync(AiRoutePlan plan, CancellationToken ct)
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
                return;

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

                if (outcome.WaitingForConfirmation)
                    break;
                if (outcome.Result != null && !outcome.Result.Success)
                    break;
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

            // Auto-bind continuous dieline_update calls to the active dieline TaskId when none was passed explicitly.
            if (string.Equals(tool.Name, "dieline_update", StringComparison.OrdinalIgnoreCase))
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
            return "执行 " + toolName;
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

        private void TrimConversationHistoryLocked(int maxUserTurns)
        {
            if (_conversationHistory.Count <= 3 || maxUserTurns <= 0)
                return;

            // Count user turns from index 1 onward; never split an assistant(tool_calls)+tool pair!
            int userStarts = 0;
            int keepFrom = 1;
            for (int i = _conversationHistory.Count - 1; i >= 1; i--)
            {
                object roleObj;
                if (_conversationHistory[i].TryGetValue("role", out roleObj)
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

            if (keepFrom > 1)
            {
                _conversationHistory.RemoveRange(1, keepFrom - 1);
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
