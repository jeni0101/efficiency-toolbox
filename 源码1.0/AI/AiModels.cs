using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Toolbox.Core;

namespace Toolbox.AI
{
    public enum ChatMessageRole
    {
        User,
        Assistant,
        Tool,
        System
    }

    public enum AiCardKind
    {
        None,
        Confirmation,
        Progress,
        Result,
        Error,
        ToolTrace,
        Choice
    }

    public enum AiConfirmationStatus
    {
        Pending,
        Approved,
        Cancelled,
        Executed
    }

    public enum AiEngineSource
    {
        Online,
        Offline
    }

    public enum AiTurnUpdateKind
    {
        EntryAdded,
        EntryUpdated,
        StreamingUpdated,
        BusyChanged,
        ConversationReset,
        ConversationRestored,
        StatusChanged
    }

    public enum AiRouteActionKind
    {
        Default,
        Help,
        Navigate,
        PrefillTool,
        ProofNeedFiles,
        ProofPairingConfirm,
        DisambiguateFiles,
        Chat
    }

    public sealed class AiAttachment
    {
        public string Path { get; set; }
        public string DisplayName { get; set; }
        public bool IsDirectory { get; set; }
        public string Extension { get; set; }
        public string SizeText { get; set; }
        public bool Exists { get; set; }
        public string InvalidReason { get; set; }

        public AiAttachment()
        {
            Path = "";
            DisplayName = "";
            Extension = "";
            SizeText = "";
            Exists = false;
            InvalidReason = "";
        }

        public static AiAttachment FromPath(string path)
        {
            AiAttachment att = new AiAttachment();
            if (string.IsNullOrWhiteSpace(path))
                return att;

            string cleaned = path.Trim();
            att.Path = cleaned;

            try
            {
                if (Directory.Exists(cleaned))
                {
                    att.IsDirectory = true;
                    att.Exists = true;
                    DirectoryInfo di = new DirectoryInfo(cleaned);
                    att.DisplayName = string.IsNullOrEmpty(di.Name) ? cleaned : di.Name;
                    att.Extension = "";
                    att.SizeText = "文件夹";
                    return att;
                }

                if (File.Exists(cleaned))
                {
                    FileInfo fi = new FileInfo(cleaned);
                    att.IsDirectory = false;
                    att.Exists = true;
                    att.DisplayName = fi.Name;
                    att.Extension = (fi.Extension ?? "").ToLowerInvariant();
                    att.SizeText = FormatBytes(fi.Length);
                    return att;
                }
            }
            catch
            {
                // Fall through to path-only metadata.
            }

            att.Exists = false;
            att.DisplayName = System.IO.Path.GetFileName(cleaned);
            if (string.IsNullOrEmpty(att.DisplayName))
                att.DisplayName = cleaned;
            try
            {
                att.Extension = (System.IO.Path.GetExtension(cleaned) ?? "").ToLowerInvariant();
            }
            catch
            {
                att.Extension = "";
            }
            att.SizeText = "";
            return att;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0)
                return "";
            if (bytes < 1024)
                return bytes + " B";
            if (bytes < 1024 * 1024)
                return (bytes / 1024.0).ToString("0.#") + " KB";
            if (bytes < 1024L * 1024L * 1024L)
                return (bytes / (1024.0 * 1024.0)).ToString("0.##") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.##") + " GB";
        }

        public static string FormatMiddleEllipsis(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || maxChars < 8 || text.Length <= maxChars)
                return text ?? "";

            int extIdx = text.LastIndexOf('.');
            string ext = (extIdx > 0 && extIdx >= text.Length - 6) ? text.Substring(extIdx) : "";
            int keepTail = Math.Max(4, Math.Min(ext.Length + 4, maxChars / 2 - 1));
            int keepHead = Math.Max(3, maxChars - keepTail - 1);
            if (keepHead + keepTail + 1 >= text.Length)
                return text;
            return text.Substring(0, keepHead) + "…" + text.Substring(text.Length - keepTail);
        }
    }

    /// <summary>
    /// Bidirectional session-scoped alias table that keeps local file/directory paths
    /// off remote LLM prompts while deterministically mapping aliases back to real local paths.
    /// </summary>
    public sealed class AiPathAliasMap
    {
        private static readonly Regex DrivePathRegex = new Regex(
            @"(?:[A-Za-z]:\\|\\\\[^\\/\r\n]+\\)[^\r\n""'<>|,;，；（）()\[\]]+",
            RegexOptions.Compiled);

        private readonly object _sync = new object();
        private readonly Dictionary<string, string> _realToAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _aliasToReal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _aliasToMeta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private int _fileSeq;
        private int _folderSeq;

        public int Count
        {
            get
            {
                lock (_sync) { return _aliasToReal.Count; }
            }
        }

        public void Clear()
        {
            lock (_sync)
            {
                _realToAlias.Clear();
                _aliasToReal.Clear();
                _aliasToMeta.Clear();
                _fileSeq = 0;
                _folderSeq = 0;
            }
        }

        public string RegisterPath(string realPath)
        {
            if (string.IsNullOrWhiteSpace(realPath))
                return "";

            string cleaned = realPath.Trim();
            if (string.Equals(cleaned, "sample", StringComparison.OrdinalIgnoreCase))
                return cleaned;

            lock (_sync)
            {
                string existing;
                if (_realToAlias.TryGetValue(cleaned, out existing))
                    return existing;

                // If caller passed an already-known alias, return it as-is.
                if (_aliasToReal.ContainsKey(cleaned))
                    return cleaned;

                bool isDir = false;
                string ext = "";
                string sizeText = "";
                try
                {
                    if (Directory.Exists(cleaned))
                    {
                        isDir = true;
                        sizeText = "目录";
                    }
                    else
                    {
                        ext = (Path.GetExtension(cleaned) ?? "").ToLowerInvariant();
                        if (File.Exists(cleaned))
                        {
                            FileInfo fi = new FileInfo(cleaned);
                            sizeText = AiAttachment.FormatBytes(fi.Length);
                        }
                    }
                }
                catch
                {
                    try { ext = (Path.GetExtension(cleaned) ?? "").ToLowerInvariant(); }
                    catch { ext = ""; }
                }

                string alias;
                if (isDir)
                {
                    _folderSeq++;
                    alias = "folder_" + _folderSeq;
                }
                else
                {
                    _fileSeq++;
                    alias = "file_" + _fileSeq + (string.IsNullOrEmpty(ext) ? "" : ext);
                }

                _realToAlias[cleaned] = alias;
                _aliasToReal[alias] = cleaned;
                _aliasToMeta[alias] = isDir
                    ? "目录"
                    : (string.IsNullOrEmpty(sizeText) ? "文件" : ("文件 " + sizeText));
                return alias;
            }
        }

        public string RegisterAttachment(AiAttachment att)
        {
            if (att == null || string.IsNullOrWhiteSpace(att.Path))
                return "";

            string alias = RegisterPath(att.Path);
            lock (_sync)
            {
                string meta = att.IsDirectory
                    ? "目录"
                    : ("文件" + (string.IsNullOrEmpty(att.SizeText) ? "" : (" " + att.SizeText)));
                _aliasToMeta[alias] = meta;
            }
            return alias;
        }

        public string GetMetadata(string alias)
        {
            if (string.IsNullOrEmpty(alias))
                return "";
            lock (_sync)
            {
                string meta;
                return _aliasToMeta.TryGetValue(alias, out meta) ? meta : "";
            }
        }

        public bool TryResolveAlias(string candidate, out string realPath)
        {
            realPath = null;
            if (string.IsNullOrWhiteSpace(candidate))
                return false;

            string trimmed = candidate.Trim();
            lock (_sync)
            {
                if (_aliasToReal.TryGetValue(trimmed, out realPath))
                    return true;

                // Also tolerate wrapped alias tokens like "<file_1.pdf>" or "@file_1.pdf".
                string stripped = trimmed.Trim('<', '>', '@', '"', '\'');
                if (_aliasToReal.TryGetValue(stripped, out realPath))
                    return true;
            }
            return false;
        }

        public string ResolveText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? "";

            string exact;
            if (TryResolveAlias(text, out exact))
                return exact;

            List<KeyValuePair<string, string>> snapshot;
            lock (_sync)
            {
                if (_aliasToReal.Count == 0)
                    return text;
                snapshot = new List<KeyValuePair<string, string>>(_aliasToReal);
            }

            // Replace longest aliases first so file_10.pdf is resolved before file_1.pdf.
            snapshot.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b)
            {
                return b.Key.Length.CompareTo(a.Key.Length);
            });

            string result = text;
            for (int i = 0; i < snapshot.Count; i++)
            {
                string alias = snapshot[i].Key;
                string real = snapshot[i].Value;
                if (result.IndexOf(alias, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    result = ReplaceCaseInsensitive(result, alias, real);
                }
            }
            return result;
        }

        public Dictionary<string, object> ResolveArguments(Dictionary<string, object> args)
        {
            Dictionary<string, object> resolved = new Dictionary<string, object>();
            if (args == null)
                return resolved;

            foreach (KeyValuePair<string, object> kv in args)
            {
                resolved[kv.Key] = ResolveValue(kv.Value);
            }
            return resolved;
        }

        private object ResolveValue(object value)
        {
            if (value == null)
                return null;

            string str = value as string;
            if (str != null)
                return ResolveText(str);

            string[] strArr = value as string[];
            if (strArr != null)
            {
                string[] copy = new string[strArr.Length];
                for (int i = 0; i < strArr.Length; i++)
                    copy[i] = ResolveText(strArr[i]);
                return copy;
            }

            Dictionary<string, object> dict = value as Dictionary<string, object>;
            if (dict != null)
                return ResolveArguments(dict);

            ArrayList arrList = value as ArrayList;
            if (arrList != null)
            {
                ArrayList copy = new ArrayList(arrList.Count);
                for (int i = 0; i < arrList.Count; i++)
                    copy.Add(ResolveValue(arrList[i]));
                return copy;
            }

            IList list = value as IList;
            if (list != null)
            {
                List<object> copy = new List<object>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    copy.Add(ResolveValue(list[i]));
                return copy;
            }

            return value;
        }

        public string RedactText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? "";

            string result = text;
            List<KeyValuePair<string, string>> snapshot;
            lock (_sync)
            {
                snapshot = new List<KeyValuePair<string, string>>(_realToAlias);
            }

            snapshot.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b)
            {
                return b.Key.Length.CompareTo(a.Key.Length);
            });

            for (int i = 0; i < snapshot.Count; i++)
            {
                string real = snapshot[i].Key;
                string alias = snapshot[i].Value;
                if (!string.IsNullOrEmpty(real) && result.IndexOf(real, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    result = ReplaceCaseInsensitive(result, real, alias);
                }
            }

            // Redact any remaining local Windows drive / UNC path by registering an alias for it.
            result = DrivePathRegex.Replace(result, delegate(Match m)
            {
                string raw = m.Value;
                if (string.IsNullOrWhiteSpace(raw))
                    return raw;
                return RegisterPath(raw);
            });

            return result;
        }

        public object RedactObject(object value)
        {
            if (value == null)
                return null;

            string str = value as string;
            if (str != null)
                return RedactText(str);

            string[] strArr = value as string[];
            if (strArr != null)
            {
                string[] copy = new string[strArr.Length];
                for (int i = 0; i < strArr.Length; i++)
                    copy[i] = RedactText(strArr[i]);
                return copy;
            }

            Dictionary<string, object> dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                Dictionary<string, object> copy = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in dict)
                    copy[kv.Key] = RedactObject(kv.Value);
                return copy;
            }

            IList list = value as IList;
            if (list != null)
            {
                List<object> copy = new List<object>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    copy.Add(RedactObject(list[i]));
                return copy;
            }

            return value;
        }

        public string BuildDisclosureSummary(IList<AiAttachment> attachments)
        {
            if (attachments == null || attachments.Count == 0)
                return "在线发送内容：文本指令与工具定义，不含本地文件路径与文件内容。";

            List<string> parts = new List<string>();
            for (int i = 0; i < attachments.Count; i++)
            {
                AiAttachment a = attachments[i];
                if (a == null || string.IsNullOrWhiteSpace(a.Path))
                    continue;
                string alias = RegisterAttachment(a);
                string meta = GetMetadata(alias);
                parts.Add(string.IsNullOrEmpty(meta) ? alias : (alias + "（" + meta + "）"));
            }

            if (parts.Count == 0)
                return "在线发送内容：文本指令与工具定义，不含本地文件路径与文件内容。";

            return "在线仅发送文本指令与附件别名元信息（" + string.Join("、", parts.ToArray()) + "），不上传文件内容与本地真实路径。";
        }

        private static string ReplaceCaseInsensitive(string source, string find, string replace)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(find))
                return source ?? "";

            StringBuilder sb = new StringBuilder(source.Length);
            int idx = 0;
            while (idx < source.Length)
            {
                int found = source.IndexOf(find, idx, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    sb.Append(source, idx, source.Length - idx);
                    break;
                }
                sb.Append(source, idx, found - idx);
                sb.Append(replace);
                idx = found + find.Length;
            }
            return sb.ToString();
        }
    }

    public sealed class AiChoicePayload
    {
        public string Title { get; set; }
        public string Summary { get; set; }
        public List<AiAttachment> Files { get; set; }
        public bool PreferProofSelection { get; set; }
        public string ProofMode { get; set; }
        public bool? ProofAutoAlign { get; set; }
        public bool? ProofUseOcr { get; set; }
        public bool Resolved { get; set; }
        public string ResolvedSummary { get; set; }

        public AiChoicePayload()
        {
            Title = "";
            Summary = "";
            Files = new List<AiAttachment>();
            ProofMode = "standard";
            ResolvedSummary = "";
        }
    }

    public sealed class AiPendingConfirmation
    {
        public string Id { get; set; }
        public string ToolName { get; set; }
        public Dictionary<string, object> ToolArgs { get; set; }
        public Dictionary<string, object> ParameterSnapshot { get; set; }
        public AiConfirmationSpec Spec { get; set; }
        public AiConfirmationStatus Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public string EntryId { get; set; }
        public string ToolCallId { get; set; }

        // 7.0 immutable task binding & inline proof pairing
        public string TargetTaskId { get; set; }
        public string TargetPluginKey { get; set; }
        public bool WasBoundToExistingTask { get; set; }
        public bool RequiresExplicitConfirmation { get; set; }
        public bool IsProofPairing { get; set; }
        public string ProofOldFile { get; set; }
        public string ProofNewFile { get; set; }
        public string ProofMode { get; set; }
        public bool ProofAutoAlign { get; set; }
        public bool ProofUseOcr { get; set; }
        public string ProofConditionSummary { get; set; }
        public List<string> ExtraFiles { get; set; }
        public int Revision { get; set; }

        public AiPendingConfirmation()
        {
            Id = Guid.NewGuid().ToString("N");
            ToolName = "";
            ToolArgs = new Dictionary<string, object>();
            ParameterSnapshot = new Dictionary<string, object>();
            Status = AiConfirmationStatus.Pending;
            CreatedAt = DateTime.Now;
            EntryId = "";
            ToolCallId = "";
            TargetTaskId = "";
            TargetPluginKey = "";
            ProofOldFile = "";
            ProofNewFile = "";
            ProofMode = "standard";
            ProofAutoAlign = true;
            ProofUseOcr = false;
            ProofConditionSummary = "";
            ExtraFiles = new List<string>();
        }
    }

    public sealed class AiOperationStep
    {
        public string Id { get; set; }
        public string ToolName { get; set; }
        public string DisplayLabel { get; set; }
        public string ArgsSummary { get; set; }
        public string ResultSummary { get; set; }
        public bool IsRunning { get; set; }
        public bool IsSuccess { get; set; }
        public bool IsError { get; set; }
        public bool IsWaitingConfirmation { get; set; }
        public long DurationMs { get; set; }
        public string ThumbnailPath { get; set; }
        public string OutputFolder { get; set; }
        public string ReportPath { get; set; }
        public string NavigateKey { get; set; }
        public string TargetTaskId { get; set; }
        public string ProgressText { get; set; }

        public AiOperationStep()
        {
            Id = Guid.NewGuid().ToString("N");
            ToolName = "";
            DisplayLabel = "";
            ArgsSummary = "";
            ResultSummary = "";
            ThumbnailPath = "";
            OutputFolder = "";
            ReportPath = "";
            NavigateKey = "";
            TargetTaskId = "";
            ProgressText = "";
        }
    }

    public sealed class AiQuickOption
    {
        public string Label { get; set; }
        public string ReplyText { get; set; }
        public string Detail { get; set; }
        public bool IsPrimary { get; set; }

        public AiQuickOption()
        {
            Label = "";
            ReplyText = "";
            Detail = "";
            IsPrimary = false;
        }
    }

    public sealed class AiChatEntry
    {
        public string Id { get; set; }
        public ChatMessageRole Role { get; set; }
        public string Text { get; set; }
        public DateTime Timestamp { get; set; }
        public List<AiAttachment> Attachments { get; set; }
        public AiCardKind CardKind { get; set; }
        public AiPendingConfirmation Confirmation { get; set; }
        public AiChoicePayload Choice { get; set; }
        public AiToolResult Result { get; set; }
        public string ProgressText { get; set; }
        public bool IsBusy { get; set; }
        public bool IsStopped { get; set; }
        public AiEngineSource SourceEngine { get; set; }
        public string ToolName { get; set; }
        public string TargetTaskId { get; set; }
        public string ConfirmationId { get; set; }
        public bool IsRetryable { get; set; }
        public string RetryPrompt { get; set; }
        public List<string> RetryAttachments { get; set; }
        public bool ShowExampleHints { get; set; }
        public bool ShowSettingsAction { get; set; }

        // Structured Thinking, Streaming, Operation Steps & Regenerate Support
        public string ThinkingContent { get; set; }
        public long ThinkingDurationMs { get; set; }
        public bool IsThinkingLive { get; set; }
        public bool ThinkingExpanded { get; set; }
        public bool IsStreaming { get; set; }
        public string LiveStatusText { get; set; }
        public List<AiOperationStep> OperationSteps { get; set; }
        public string SourceUserPrompt { get; set; }
        public List<string> SourceUserAttachments { get; set; }
        public string ToolArgsSummary { get; set; }
        public long DurationMs { get; set; }
        public List<string> PreviewPaths { get; set; }
        public string NavigateKey { get; set; }
        public string OutputFolder { get; set; }
        public string ReportPath { get; set; }
        public List<AiQuickOption> QuickOptions { get; set; }

        public AiChatEntry()
        {
            Id = Guid.NewGuid().ToString("N");
            Role = ChatMessageRole.Assistant;
            Text = "";
            Timestamp = DateTime.Now;
            Attachments = new List<AiAttachment>();
            CardKind = AiCardKind.None;
            ProgressText = "";
            IsBusy = false;
            IsStopped = false;
            SourceEngine = AiEngineSource.Offline;
            ToolName = "";
            TargetTaskId = "";
            ConfirmationId = "";
            RetryPrompt = "";
            RetryAttachments = new List<string>();
            ThinkingContent = "";
            ThinkingDurationMs = 0;
            IsThinkingLive = false;
            ThinkingExpanded = false;
            IsStreaming = false;
            LiveStatusText = "";
            OperationSteps = new List<AiOperationStep>();
            SourceUserPrompt = "";
            SourceUserAttachments = new List<string>();
            ToolArgsSummary = "";
            DurationMs = 0;
            PreviewPaths = new List<string>();
            NavigateKey = "";
            OutputFolder = "";
            ReportPath = "";
            QuickOptions = new List<AiQuickOption>();
        }
    }

    public sealed class AiTurnUpdate
    {
        public AiTurnUpdateKind Kind { get; set; }
        public AiChatEntry Entry { get; set; }
        public bool IsBusy { get; set; }
        public string StatusText { get; set; }
        public AiEngineSource SourceEngine { get; set; }
        public string TargetTaskId { get; set; }
        public string ConfirmationId { get; set; }

        public AiTurnUpdate()
        {
            StatusText = "";
            SourceEngine = AiEngineSource.Offline;
            TargetTaskId = "";
            ConfirmationId = "";
        }
    }

    public sealed class AiConnectionTestResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public long LatencyMs { get; set; }

        public AiConnectionTestResult()
        {
            Message = "";
        }

        public AiConnectionTestResult(bool ok, string message, long latencyMs)
        {
            Ok = ok;
            Message = message ?? "";
            LatencyMs = latencyMs;
        }
    }

    public sealed class AiToolCall
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Dictionary<string, object> Arguments { get; set; }
        public string RawArgumentsJson { get; set; }
        public bool ArgumentsParseFailed { get; set; }
        public string ArgumentsParseError { get; set; }

        public AiToolCall()
        {
            Id = "";
            Name = "";
            Arguments = new Dictionary<string, object>();
            RawArgumentsJson = "{}";
            ArgumentsParseFailed = false;
            ArgumentsParseError = "";
        }
    }

    public sealed class AiToolDispatchOutcome
    {
        public bool Executed { get; set; }
        public bool WaitingForConfirmation { get; set; }
        public bool WriteStarted { get; set; }
        public AiToolResult Result { get; set; }
        public AiPendingConfirmation PendingConfirmation { get; set; }

        public AiToolDispatchOutcome()
        {
        }
    }

    public sealed class AiRouteStep
    {
        public string ToolName { get; set; }
        public Dictionary<string, object> Args { get; set; }
        public string Reason { get; set; }

        public AiRouteStep()
        {
            ToolName = "";
            Args = new Dictionary<string, object>();
            Reason = "";
        }

        public AiRouteStep(string toolName, Dictionary<string, object> args, string reason)
        {
            ToolName = toolName ?? "";
            Args = args ?? new Dictionary<string, object>();
            Reason = reason ?? "";
        }
    }

    public sealed class AiRoutePlan
    {
        public bool Matched { get; set; }
        public string ReplyText { get; set; }
        public List<AiRouteStep> Steps { get; set; }
        public double Confidence { get; set; }
        public bool OpenTaskTabDirectly { get; set; }
        public string PrefillPluginKey { get; set; }
        public Dictionary<string, object> PrefillArgs { get; set; }
        public List<string> PrefilledFields { get; set; }
        public List<string> MissingFields { get; set; }
        public Dictionary<string, string> FieldHints { get; set; }
        public List<string> AttachedFiles { get; set; }
        public string HelpTopicId { get; set; }

        // 7.0 unified routing metadata
        public AiRouteActionKind ActionKind { get; set; }
        public bool NeedsProofPairing { get; set; }
        public bool MissingSecondProofFile { get; set; }
        public List<string> CandidateFiles { get; set; }
        public string ProofOldFile { get; set; }
        public string ProofNewFile { get; set; }
        public string ProofMode { get; set; }
        public bool? ProofAutoAlign { get; set; }
        public bool? ProofUseOcr { get; set; }

        // Smart online/offline boundary & reasoning metadata
        public bool NeedsOnlineReasoning { get; set; }
        public bool IsAdvisoryQuery { get; set; }
        public string ReasoningNote { get; set; }

        public AiRoutePlan()
        {
            ReplyText = "";
            Steps = new List<AiRouteStep>();
            PrefillPluginKey = "";
            PrefillArgs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            PrefilledFields = new List<string>();
            MissingFields = new List<string>();
            FieldHints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AttachedFiles = new List<string>();
            HelpTopicId = "";
            ActionKind = AiRouteActionKind.Default;
            CandidateFiles = new List<string>();
            ProofOldFile = "";
            ProofNewFile = "";
            ProofMode = "standard";
            NeedsOnlineReasoning = false;
            IsAdvisoryQuery = false;
            ReasoningNote = "";
        }
    }

    public sealed class OpenAiLoopResult
    {
        public bool Success { get; set; }
        public string ReplyText { get; set; }
        public string ThinkingContent { get; set; }
        public long ThinkingDurationMs { get; set; }
        public string ErrorMessage { get; set; }
        public bool DowngradedWithoutTools { get; set; }
        public bool DowngradedWithoutVision { get; set; }
        public bool PausedForConfirmation { get; set; }
        public bool WriteToolStarted { get; set; }
        public bool TimedOut { get; set; }
        public bool Cancelled { get; set; }
        public string PrivacyDisclosure { get; set; }
        public int ToolRoundsExecuted { get; set; }
        public int SelfCorrectionRounds { get; set; }
        public bool HitMaxRounds { get; set; }
        public List<AiToolCall> ToolCallsExecuted { get; set; }

        public OpenAiLoopResult()
        {
            ReplyText = "";
            ThinkingContent = "";
            ThinkingDurationMs = 0;
            ErrorMessage = "";
            PrivacyDisclosure = "";
            SelfCorrectionRounds = 0;
            HitMaxRounds = false;
            ToolCallsExecuted = new List<AiToolCall>();
        }
    }

    public sealed class OpenAiStreamCallbacks
    {
        public Action<string> OnStatus { get; set; }
        public Action<string> OnThinkingDelta { get; set; }
        public Action<string> OnContentDelta { get; set; }
        public Action<int> OnRoundStarted { get; set; }
    }

    /// <summary>
    /// Incremental parser that separates inline &lt;think&gt;...&lt;/think&gt; tokens from visible answer tokens
    /// during SSE streaming without leaking partial tag fragments across chunk boundaries.
    /// </summary>
    public sealed class StreamingThinkFilter
    {
        private bool _inThink;
        private readonly StringBuilder _pending = new StringBuilder();

        public bool IsInsideThink { get { return _inThink; } }

        public void Reset()
        {
            _inThink = false;
            _pending.Length = 0;
        }

        public void Feed(string chunk, Action<string> onThinking, Action<string> onContent)
        {
            if (string.IsNullOrEmpty(chunk))
                return;

            _pending.Append(chunk);

            while (_pending.Length > 0)
            {
                string buf = _pending.ToString();
                if (!_inThink)
                {
                    int openIdx = buf.IndexOf("<think", StringComparison.OrdinalIgnoreCase);
                    if (openIdx >= 0)
                    {
                        if (openIdx > 0 && onContent != null)
                            onContent(buf.Substring(0, openIdx));

                        int gt = buf.IndexOf('>', openIdx + 6);
                        if (gt >= 0)
                        {
                            _pending.Remove(0, gt + 1);
                            _inThink = true;
                            continue;
                        }

                        // Incomplete opening tag at end of buffer — wait unless abnormally long
                        if (buf.Length - openIdx <= 24)
                        {
                            if (openIdx > 0)
                                _pending.Remove(0, openIdx);
                            break;
                        }

                        // Not a real <think...> tag; emit '<' and continue
                        if (onContent != null) onContent("<");
                        _pending.Remove(0, openIdx + 1);
                        continue;
                    }

                    int keep = MatchTrailingTagPrefix(buf, "<think");
                    int emitLen = buf.Length - keep;
                    if (emitLen > 0)
                    {
                        if (onContent != null) onContent(buf.Substring(0, emitLen));
                        _pending.Remove(0, emitLen);
                    }
                    break;
                }
                else
                {
                    int closeIdx = buf.IndexOf("</think>", StringComparison.OrdinalIgnoreCase);
                    if (closeIdx >= 0)
                    {
                        if (closeIdx > 0 && onThinking != null)
                            onThinking(buf.Substring(0, closeIdx));
                        _pending.Remove(0, closeIdx + 8);
                        _inThink = false;
                        continue;
                    }

                    int keep = MatchTrailingTagPrefix(buf, "</think>");
                    int emitLen = buf.Length - keep;
                    if (emitLen > 0)
                    {
                        if (onThinking != null) onThinking(buf.Substring(0, emitLen));
                        _pending.Remove(0, emitLen);
                    }
                    break;
                }
            }
        }

        public void Flush(Action<string> onThinking, Action<string> onContent)
        {
            if (_pending.Length == 0)
                return;
            string rem = _pending.ToString();
            _pending.Length = 0;
            if (_inThink)
            {
                if (onThinking != null) onThinking(rem);
            }
            else
            {
                if (onContent != null) onContent(rem);
            }
        }

        private static int MatchTrailingTagPrefix(string buf, string tag)
        {
            int maxLen = Math.Min(buf.Length, tag.Length - 1);
            for (int len = maxLen; len >= 1; len--)
            {
                if (string.Compare(buf, buf.Length - len, tag, 0, len, StringComparison.OrdinalIgnoreCase) == 0)
                    return len;
            }
            return 0;
        }
    }

    public enum AiTableAlignment
    {
        Left = 0,
        Center = 1,
        Right = 2
    }

    public enum AiMarkdownBlockKind
    {
        Paragraph,
        Heading,
        BulletList,
        OrderedList,
        CodeBlock,
        Blockquote,
        Table,
        HorizontalRule
    }

    public enum AiMarkdownInlineKind
    {
        Text,
        Bold,
        Italic,
        BoldItalic,
        Strikethrough,
        Code,
        BoldCode,
        Link
    }

    public sealed class AiMarkdownInline
    {
        public AiMarkdownInlineKind Kind { get; set; }
        public string Text { get; set; }
        public string Url { get; set; }

        public AiMarkdownInline(AiMarkdownInlineKind kind, string text)
            : this(kind, text, "")
        {
        }

        public AiMarkdownInline(AiMarkdownInlineKind kind, string text, string url)
        {
            Kind = kind;
            Text = text ?? "";
            Url = url ?? "";
        }
    }

    public sealed class AiMarkdownBlock
    {
        public AiMarkdownBlockKind Kind { get; set; }
        public int HeadingLevel { get; set; }
        public string Text { get; set; }
        public string Language { get; set; }
        public List<string> Items { get; set; }
        public List<string> OrderedNumbers { get; set; }
        public List<int> ItemIndentLevels { get; set; }
        public List<string[]> TableRows { get; set; }
        public bool TableHasHeader { get; set; }
        public List<AiTableAlignment> TableAlignments { get; set; }

        public AiMarkdownBlock()
        {
            Kind = AiMarkdownBlockKind.Paragraph;
            Text = "";
            Language = "";
            Items = new List<string>();
            OrderedNumbers = new List<string>();
            ItemIndentLevels = new List<int>();
            TableRows = new List<string[]>();
            TableHasHeader = true;
            TableAlignments = new List<AiTableAlignment>();
        }
    }

    /// <summary>
    /// Pure C# 5 Markdown parser + Thinking tag extractor shared by AiViews (WPF native renderer) and unit tests.
    /// Guarantees zero raw `**` / `` ` `` / `###` clutter in rendered replies.
    /// </summary>
    public static class AiMarkdownParser
    {
        private static readonly Regex ThinkBlockRegex = new Regex(
            @"<think\b[^>]*>([\s\S]*?)</think>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UnclosedThinkRegex = new Regex(
            @"<think\b[^>]*>([\s\S]*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HeadingRegex = new Regex(
            @"^\s{0,3}(#{1,6})(?:\s+|(?=[\u4E00-\u9FFF\u3000-\u303F\uFF00-\uFFEF]))(.+?)\s*#*\s*$",
            RegexOptions.Compiled);

        private static readonly Regex BulletRegex = new Regex(
            @"^([ \t]*)([-*+•·])\s+(.+)$",
            RegexOptions.Compiled);

        private static readonly Regex OrderedRegex = new Regex(
            @"^([ \t]*)(\d{1,3})[\.\)、]\s+(.+)$",
            RegexOptions.Compiled);

        private static readonly Regex HrRegex = new Regex(
            @"^\s*(?:[-*_]\s*){3,}$",
            RegexOptions.Compiled);

        private static readonly Regex HtmlBrRegex = new Regex(
            @"<br\s*/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TableSepCellRegex = new Regex(
            @"^\s*:?[-—–]{1,}:?\s*$",
            RegexOptions.Compiled);

        private static readonly Regex StreamingPartialSepRegex = new Regex(
            @"^\s*[\|｜][\s:\-—–\|｜]*$",
            RegexOptions.Compiled);

        public static void ExtractThinking(string rawContent, string reasoningField, out string cleanAnswer, out string thinking)
        {
            StringBuilder thinkSb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(reasoningField))
            {
                thinkSb.Append(reasoningField.Trim());
            }

            string body = rawContent ?? "";
            if (!string.IsNullOrEmpty(body) && body.IndexOf("<think", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                MatchCollection matches = ThinkBlockRegex.Matches(body);
                for (int i = 0; i < matches.Count; i++)
                {
                    string inner = (matches[i].Groups[1].Value ?? "").Trim();
                    if (inner.Length > 0)
                    {
                        if (thinkSb.Length > 0) thinkSb.AppendLine().AppendLine();
                        thinkSb.Append(inner);
                    }
                }
                body = ThinkBlockRegex.Replace(body, "");

                Match unclosed = UnclosedThinkRegex.Match(body);
                if (unclosed.Success)
                {
                    string inner = (unclosed.Groups[1].Value ?? "").Trim();
                    if (inner.Length > 0)
                    {
                        if (thinkSb.Length > 0) thinkSb.AppendLine().AppendLine();
                        thinkSb.Append(inner);
                    }
                    body = UnclosedThinkRegex.Replace(body, "");
                }
            }

            thinking = thinkSb.ToString().Trim();
            cleanAnswer = body.Trim();
        }

        public static List<AiMarkdownBlock> ParseBlocks(string markdown)
        {
            return ParseBlocks(markdown, false);
        }

        public static List<AiMarkdownBlock> ParseBlocks(string markdown, bool isStreaming)
        {
            List<AiMarkdownBlock> blocks = new List<AiMarkdownBlock>();
            if (string.IsNullOrEmpty(markdown))
                return blocks;

            string normalized = markdown.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] lines = normalized.Split('\n');
            int i = 0;

            while (i < lines.Length)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (trimmed.Length == 0)
                {
                    i++;
                    continue;
                }

                // 1. Fenced code block ```lang
                if (trimmed.StartsWith("```"))
                {
                    string lang = trimmed.Length > 3 ? trimmed.Substring(3).Trim() : "";
                    StringBuilder codeSb = new StringBuilder();
                    i++;
                    while (i < lines.Length && !lines[i].Trim().StartsWith("```"))
                    {
                        if (codeSb.Length > 0) codeSb.Append('\n');
                        codeSb.Append(lines[i]);
                        i++;
                    }
                    if (i < lines.Length && lines[i].Trim().StartsWith("```"))
                        i++;

                    AiMarkdownBlock cb = new AiMarkdownBlock();
                    cb.Kind = AiMarkdownBlockKind.CodeBlock;
                    cb.Language = lang;
                    cb.Text = codeSb.ToString();
                    blocks.Add(cb);
                    continue;
                }

                // 2. Horizontal rule --- / *** / ___ (skip if this line is actually a pipe table separator)
                if (HrRegex.IsMatch(line) && !HasUnescapedTablePipe(line))
                {
                    blocks.Add(new AiMarkdownBlock { Kind = AiMarkdownBlockKind.HorizontalRule });
                    i++;
                    continue;
                }

                // 3. Heading # / ## / ### / ####
                Match hm = HeadingRegex.Match(line);
                if (hm.Success)
                {
                    blocks.Add(new AiMarkdownBlock
                    {
                        Kind = AiMarkdownBlockKind.Heading,
                        HeadingLevel = Math.Min(4, hm.Groups[1].Value.Length),
                        Text = NormalizeHtmlFragments(hm.Groups[2].Value.Trim())
                    });
                    i++;
                    continue;
                }

                // 4. Table (header | ... + separator | --- | --- |, plus streaming partial table header)
                int sepLineIdx;
                List<AiTableAlignment> sepAligns;
                bool isStreamingHeaderOnly;
                if (TryDetectTableStart(lines, i, isStreaming, out sepLineIdx, out sepAligns, out isStreamingHeaderOnly))
                {
                    AiMarkdownBlock tb = ParseTableBlock(lines, ref i, sepLineIdx, sepAligns, isStreamingHeaderOnly, isStreaming);
                    if (tb != null && tb.TableRows.Count > 0)
                    {
                        blocks.Add(tb);
                    }
                    continue;
                }

                // 5. Blockquote > ...
                if (trimmed.StartsWith(">"))
                {
                    StringBuilder qSb = new StringBuilder();
                    while (i < lines.Length && lines[i].Trim().StartsWith(">"))
                    {
                        string qLine = lines[i].Trim().Substring(1).TrimStart();
                        if (qSb.Length > 0) qSb.Append('\n');
                        qSb.Append(NormalizeHtmlFragments(qLine));
                        i++;
                    }
                    blocks.Add(new AiMarkdownBlock
                    {
                        Kind = AiMarkdownBlockKind.Blockquote,
                        Text = qSb.ToString()
                    });
                    continue;
                }

                // 6. Bullet list (supports nested indentation via ItemIndentLevels)
                Match bm = BulletRegex.Match(line);
                if (bm.Success)
                {
                    AiMarkdownBlock bl = new AiMarkdownBlock { Kind = AiMarkdownBlockKind.BulletList };
                    while (i < lines.Length)
                    {
                        string cur = lines[i];
                        Match m = BulletRegex.Match(cur);
                        if (m.Success)
                        {
                            bl.Items.Add(NormalizeHtmlFragments(m.Groups[3].Value.Trim()));
                            bl.ItemIndentLevels.Add(ComputeIndentLevel(m.Groups[1].Value));
                            i++;
                        }
                        else if (IsListContinuationLine(lines, i, isStreaming) && bl.Items.Count > 0)
                        {
                            bl.Items[bl.Items.Count - 1] = bl.Items[bl.Items.Count - 1] + " " + NormalizeHtmlFragments(cur.Trim());
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    blocks.Add(bl);
                    continue;
                }

                // 7. Ordered list (supports nested indentation via ItemIndentLevels)
                Match om = OrderedRegex.Match(line);
                if (om.Success)
                {
                    AiMarkdownBlock ol = new AiMarkdownBlock { Kind = AiMarkdownBlockKind.OrderedList };
                    while (i < lines.Length)
                    {
                        string cur = lines[i];
                        Match m = OrderedRegex.Match(cur);
                        if (m.Success)
                        {
                            ol.OrderedNumbers.Add(m.Groups[2].Value + ".");
                            ol.Items.Add(NormalizeHtmlFragments(m.Groups[3].Value.Trim()));
                            ol.ItemIndentLevels.Add(ComputeIndentLevel(m.Groups[1].Value));
                            i++;
                        }
                        else if (IsListContinuationLine(lines, i, isStreaming) && ol.Items.Count > 0)
                        {
                            ol.Items[ol.Items.Count - 1] = ol.Items[ol.Items.Count - 1] + " " + NormalizeHtmlFragments(cur.Trim());
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    blocks.Add(ol);
                    continue;
                }

                // 8. Paragraph (collect contiguous plain lines)
                StringBuilder pSb = new StringBuilder();
                while (i < lines.Length)
                {
                    string cur = lines[i];
                    string curTrim = cur.Trim();
                    int tmpSep;
                    List<AiTableAlignment> tmpAlign;
                    bool tmpStreamHdr;
                    if (curTrim.Length == 0
                        || curTrim.StartsWith("```")
                        || curTrim.StartsWith(">")
                        || (HrRegex.IsMatch(cur) && !HasUnescapedTablePipe(cur))
                        || HeadingRegex.IsMatch(cur)
                        || BulletRegex.IsMatch(cur)
                        || OrderedRegex.IsMatch(cur)
                        || TryDetectTableStart(lines, i, isStreaming, out tmpSep, out tmpAlign, out tmpStreamHdr))
                    {
                        break;
                    }
                    if (pSb.Length > 0) pSb.Append('\n');
                    pSb.Append(NormalizeHtmlFragments(cur));
                    i++;
                }

                if (pSb.Length > 0)
                {
                    blocks.Add(new AiMarkdownBlock
                    {
                        Kind = AiMarkdownBlockKind.Paragraph,
                        Text = pSb.ToString()
                    });
                }
                else
                {
                    // Guard against infinite loop on unexpected line
                    blocks.Add(new AiMarkdownBlock
                    {
                        Kind = AiMarkdownBlockKind.Paragraph,
                        Text = NormalizeHtmlFragments(line)
                    });
                    i++;
                }
            }

            return blocks;
        }

        public static List<AiMarkdownInline> ParseInlines(string text)
        {
            return ParseInlines(text, false);
        }

        public static List<AiMarkdownInline> ParseInlines(string text, bool isStreaming)
        {
            List<AiMarkdownInline> result = new List<AiMarkdownInline>();
            if (string.IsNullOrEmpty(text))
                return result;

            string input = NormalizeHtmlFragments(text);
            int len = input.Length;
            int pos = 0;
            StringBuilder plain = new StringBuilder();

            Action flushPlain = delegate
            {
                if (plain.Length > 0)
                {
                    result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Text, plain.ToString()));
                    plain.Length = 0;
                }
            };

            while (pos < len)
            {
                char ch = input[pos];

                // Escape \* \` \_ \~ \# \| \\ \[ \]
                if (ch == '\\' && pos + 1 < len)
                {
                    char next = input[pos + 1];
                    if (next == '*' || next == '`' || next == '_' || next == '~' || next == '#'
                        || next == '\\' || next == '|' || next == '[' || next == ']')
                    {
                        plain.Append(next);
                        pos += 2;
                        continue;
                    }
                }

                // Inline code `...`
                if (ch == '`')
                {
                    int end = input.IndexOf('`', pos + 1);
                    if (end > pos + 1)
                    {
                        flushPlain();
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Code, input.Substring(pos + 1, end - pos - 1)));
                        pos = end + 1;
                        continue;
                    }
                    if (isStreaming && pos + 1 < len && input.IndexOf('\n', pos + 1) < 0)
                    {
                        flushPlain();
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Code, input.Substring(pos + 1)));
                        pos = len;
                        continue;
                    }
                    if (isStreaming && pos + 1 == len)
                    {
                        pos = len;
                        continue;
                    }
                }

                // Bold + Italic ***...***
                if (pos + 2 < len && input[pos] == '*' && input[pos + 1] == '*' && input[pos + 2] == '*')
                {
                    int end = input.IndexOf("***", pos + 3, StringComparison.Ordinal);
                    if (end > pos + 3)
                    {
                        flushPlain();
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.BoldItalic, input.Substring(pos + 3, end - pos - 3)));
                        pos = end + 3;
                        continue;
                    }
                    if (isStreaming && input.IndexOf('\n', pos + 3) < 0)
                    {
                        string tail = input.Substring(pos + 3).TrimEnd('*');
                        if (tail.Length > 0)
                        {
                            flushPlain();
                            result.Add(new AiMarkdownInline(AiMarkdownInlineKind.BoldItalic, tail));
                        }
                        pos = len;
                        continue;
                    }
                }

                // Bold **...** or __...__ (word-boundary & dunder-identifier guard on __ so __init__/snake_case is untouched)
                bool isStarBold = pos + 1 < len && input[pos] == '*' && input[pos + 1] == '*';
                bool isUnderBold = pos + 1 < len && input[pos] == '_' && input[pos + 1] == '_'
                    && !IsAsciiIdentifierCharAt(input, pos - 1);
                if (isStarBold || isUnderBold)
                {
                    string marker = isStarBold ? "**" : "__";
                    int end = FindClosingDoubleMarker(input, pos + 2, marker, isUnderBold);
                    if (end > pos + 2)
                    {
                        string inner = input.Substring(pos + 2, end - pos - 2);
                        if (!(isUnderBold && IsLowerAsciiIdentifierToken(inner)))
                        {
                            flushPlain();
                            EmitBoldSegment(inner, result);
                            pos = end + 2;
                            continue;
                        }
                    }
                    if (isStreaming && isStarBold && input.IndexOf('\n', pos + 2) < 0)
                    {
                        string tail = input.Substring(pos + 2).TrimEnd('*');
                        if (tail.Length > 0)
                        {
                            flushPlain();
                            EmitBoldSegment(tail, result);
                        }
                        pos = len;
                        continue;
                    }
                }

                // Strikethrough ~~...~~
                if (pos + 1 < len && input[pos] == '~' && input[pos + 1] == '~')
                {
                    int end = input.IndexOf("~~", pos + 2, StringComparison.Ordinal);
                    if (end > pos + 2)
                    {
                        flushPlain();
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Strikethrough, input.Substring(pos + 2, end - pos - 2)));
                        pos = end + 2;
                        continue;
                    }
                    if (isStreaming && input.IndexOf('\n', pos + 2) < 0)
                    {
                        string tail = input.Substring(pos + 2).TrimEnd('~');
                        if (tail.Length > 0)
                        {
                            flushPlain();
                            result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Strikethrough, tail));
                        }
                        pos = len;
                        continue;
                    }
                }

                // Markdown link [label](url) -> AiMarkdownInlineKind.Link with cleaned label + Url
                if (ch == '[')
                {
                    int closeBracket = FindLinkClosingBracket(input, pos + 1);
                    if (closeBracket > pos + 1 && closeBracket + 1 < len && input[closeBracket + 1] == '(')
                    {
                        int closeParen = FindLinkClosingParen(input, closeBracket + 2);
                        if (closeParen > closeBracket + 2)
                        {
                            string linkLabel = input.Substring(pos + 1, closeBracket - pos - 1).Trim();
                            string linkUrl = input.Substring(closeBracket + 2, closeParen - closeBracket - 2).Trim();
                            if (linkLabel.Length > 0)
                            {
                                flushPlain();
                                result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Link, StripSimpleInlineMarkers(linkLabel), linkUrl));
                                pos = closeParen + 1;
                                continue;
                            }
                        }
                    }
                }

                // Italic *...* (single asterisk; guard against math/dimensions like 135*80*40 or a*b*c)
                if (ch == '*' && pos + 1 < len && input[pos + 1] != ' ' && input[pos + 1] != '*'
                    && !IsAsciiIdentifierCharAt(input, pos - 1))
                {
                    int end = FindClosingSingleStar(input, pos + 1);
                    if (end > pos + 1 && !IsAsciiIdentifierCharAt(input, end + 1))
                    {
                        flushPlain();
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Italic, input.Substring(pos + 1, end - pos - 1)));
                        pos = end + 1;
                        continue;
                    }
                }

                plain.Append(ch);
                pos++;
            }

            flushPlain();
            return result;
        }

        private static void EmitBoldSegment(string inner, List<AiMarkdownInline> result)
        {
            if (string.IsNullOrEmpty(inner))
                return;
            if (inner.IndexOf('`') < 0)
            {
                result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Bold, inner));
                return;
            }

            int pos = 0;
            int len = inner.Length;
            StringBuilder boldPlain = new StringBuilder();
            while (pos < len)
            {
                if (inner[pos] == '`')
                {
                    int end = inner.IndexOf('`', pos + 1);
                    if (end > pos + 1)
                    {
                        if (boldPlain.Length > 0)
                        {
                            result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Bold, boldPlain.ToString()));
                            boldPlain.Length = 0;
                        }
                        result.Add(new AiMarkdownInline(AiMarkdownInlineKind.BoldCode, inner.Substring(pos + 1, end - pos - 1)));
                        pos = end + 1;
                        continue;
                    }
                }
                boldPlain.Append(inner[pos]);
                pos++;
            }
            if (boldPlain.Length > 0)
            {
                result.Add(new AiMarkdownInline(AiMarkdownInlineKind.Bold, boldPlain.ToString()));
            }
        }

        private static bool IsLowerAsciiIdentifierToken(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            bool hasLetter = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'a' && c <= 'z')
                {
                    hasLetter = true;
                    continue;
                }
                if ((c >= '0' && c <= '9') || c == '_')
                    continue;
                return false;
            }
            return hasLetter;
        }

        private static bool IsAsciiIdentifierCharAt(string text, int idx)
        {
            if (idx < 0 || idx >= text.Length)
                return false;
            char c = text[idx];
            return (c >= '0' && c <= '9')
                || (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || c == '_';
        }

        private static int FindClosingDoubleMarker(string text, int start, string marker, bool requireWordBoundaryAfter)
        {
            int idx = start;
            while (idx < text.Length)
            {
                int found = text.IndexOf(marker, idx, StringComparison.Ordinal);
                if (found < 0)
                    return -1;
                if (found > start && text[found - 1] == '\\')
                {
                    idx = found + 2;
                    continue;
                }
                if (requireWordBoundaryAfter && IsAsciiIdentifierCharAt(text, found + 2))
                {
                    idx = found + 2;
                    continue;
                }
                return found;
            }
            return -1;
        }

        private static int FindLinkClosingBracket(string text, int start)
        {
            bool inCode = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') return -1;
                if (c == '\\' && i + 1 < text.Length) { i++; continue; }
                if (c == '`') { inCode = !inCode; continue; }
                if (!inCode && c == ']') return i;
            }
            return -1;
        }

        private static int FindLinkClosingParen(string text, int start)
        {
            int depth = 0;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') return -1;
                if (c == '\\' && i + 1 < text.Length) { i++; continue; }
                if (c == '(') { depth++; continue; }
                if (c == ')')
                {
                    if (depth == 0) return i;
                    depth--;
                }
            }
            return -1;
        }

        private static string StripSimpleInlineMarkers(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            string s = text.Trim();
            if (s.Length >= 4 && s.StartsWith("**") && s.EndsWith("**"))
                s = s.Substring(2, s.Length - 4).Trim();
            if (s.Length >= 2 && s.StartsWith("`") && s.EndsWith("`"))
                s = s.Substring(1, s.Length - 2).Trim();
            return s;
        }

        private static int FindClosingSingleStar(string text, int start)
        {
            for (int i = start; i < text.Length; i++)
            {
                if (text[i] == '\n')
                    return -1;
                if (text[i] == '\\' && i + 1 < text.Length)
                {
                    i++;
                    continue;
                }
                if (text[i] == '*')
                {
                    if (i + 1 < text.Length && text[i + 1] == '*')
                    {
                        i++;
                        continue;
                    }
                    if (text[i - 1] != ' ')
                        return i;
                }
            }
            return -1;
        }

        private static int ComputeIndentLevel(string leadingWhitespace)
        {
            if (string.IsNullOrEmpty(leadingWhitespace))
                return 0;
            int spaces = 0;
            for (int i = 0; i < leadingWhitespace.Length; i++)
                spaces += (leadingWhitespace[i] == '\t') ? 4 : 1;
            if (spaces < 2)
                return 0;
            int level = spaces / 2;
            return level > 3 ? 3 : level;
        }

        private static bool IsListContinuationLine(string[] lines, int idx, bool isStreaming)
        {
            if (idx < 0 || idx >= lines.Length)
                return false;
            string cur = lines[idx];
            if (string.IsNullOrWhiteSpace(cur))
                return false;
            if (!(cur.StartsWith("  ") || cur.StartsWith("\t")))
                return false;
            string trim = cur.Trim();
            if (trim.StartsWith("```") || trim.StartsWith(">"))
                return false;
            if (BulletRegex.IsMatch(cur) || OrderedRegex.IsMatch(cur) || HeadingRegex.IsMatch(cur))
                return false;
            if (HrRegex.IsMatch(cur) && !HasUnescapedTablePipe(cur))
                return false;
            int tmpSep;
            List<AiTableAlignment> tmpAlign;
            bool tmpStreamHdr;
            if (TryDetectTableStart(lines, idx, isStreaming, out tmpSep, out tmpAlign, out tmpStreamHdr))
                return false;
            return true;
        }

        private static string NormalizeHtmlFragments(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            string s = text;
            if (s.IndexOf('<') >= 0)
            {
                s = HtmlBrRegex.Replace(s, "\n");
            }
            if (s.IndexOf('&') >= 0)
            {
                s = s.Replace("&nbsp;", " ")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">")
                    .Replace("&amp;", "&");
            }
            return s;
        }

        private static bool IsTableRowCandidate(string line, int expectedCols)
        {
            if (string.IsNullOrWhiteSpace(line) || !HasUnescapedTablePipe(line))
                return false;
            string trim = line.Trim();
            if (trim.StartsWith("|") || trim.StartsWith("｜") || trim.EndsWith("|") || trim.EndsWith("｜"))
                return true;
            string[] cells = SplitTableRowRaw(line);
            return cells.Length >= expectedCols || cells.Length >= 2;
        }

        private static bool HasUnescapedTablePipe(string line)
        {
            if (string.IsNullOrEmpty(line))
                return false;
            bool inCode = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '\\' && i + 1 < line.Length)
                {
                    i++;
                    continue;
                }
                if (c == '`')
                {
                    inCode = !inCode;
                    continue;
                }
                if (!inCode && (c == '|' || c == '｜'))
                    return true;
            }
            return false;
        }

        private static bool TryParseTableSeparator(string line, out List<AiTableAlignment> alignments)
        {
            alignments = null;
            if (string.IsNullOrWhiteSpace(line) || !HasUnescapedTablePipe(line))
                return false;

            string[] cells = SplitTableRowRaw(line);
            if (cells == null || cells.Length == 0)
                return false;

            List<AiTableAlignment> parsed = new List<AiTableAlignment>(cells.Length);
            bool sawDash = false;
            for (int i = 0; i < cells.Length; i++)
            {
                string c = (cells[i] ?? "").Trim();
                if (c.Length == 0 || !TableSepCellRegex.IsMatch(c))
                    return false;
                sawDash = true;
                bool leftColon = c.StartsWith(":");
                bool rightColon = c.EndsWith(":");
                if (leftColon && rightColon)
                    parsed.Add(AiTableAlignment.Center);
                else if (rightColon)
                    parsed.Add(AiTableAlignment.Right);
                else
                    parsed.Add(AiTableAlignment.Left);
            }

            if (!sawDash)
                return false;
            alignments = parsed;
            return true;
        }

        private static bool TryDetectTableStart(
            string[] lines,
            int idx,
            bool isStreaming,
            out int sepLineIdx,
            out List<AiTableAlignment> alignments,
            out bool isStreamingHeaderOnly)
        {
            sepLineIdx = -1;
            alignments = null;
            isStreamingHeaderOnly = false;

            if (idx < 0 || idx >= lines.Length)
                return false;

            string headerLine = lines[idx];
            if (string.IsNullOrWhiteSpace(headerLine) || !HasUnescapedTablePipe(headerLine))
                return false;

            // Header line itself must not be a separator line
            List<AiTableAlignment> selfSep;
            if (TryParseTableSeparator(headerLine, out selfSep))
                return false;

            // Standard case: separator on next line (idx + 1)
            if (idx + 1 < lines.Length && TryParseTableSeparator(lines[idx + 1], out alignments))
            {
                sepLineIdx = idx + 1;
                return true;
            }

            // Tolerate a single accidental blank line between header and separator (e.g. LLM output glitch)
            if (idx + 2 < lines.Length
                && string.IsNullOrWhiteSpace(lines[idx + 1])
                && TryParseTableSeparator(lines[idx + 2], out alignments))
            {
                sepLineIdx = idx + 2;
                return true;
            }

            // Streaming partial table guard: header line + partial separator at the very tail of the message
            if (isStreaming && idx + 1 == lines.Length - 1)
            {
                string nextTrim = (lines[idx + 1] ?? "").Trim();
                string hdrTrim = headerLine.Trim();
                bool looksLikePipeHeader = (hdrTrim.StartsWith("|") || hdrTrim.StartsWith("｜"));
                if (looksLikePipeHeader && nextTrim.Length > 0 && StreamingPartialSepRegex.IsMatch(nextTrim))
                {
                    sepLineIdx = idx + 1;
                    alignments = new List<AiTableAlignment>();
                    isStreamingHeaderOnly = true;
                    return true;
                }
            }

            return false;
        }

        private static AiMarkdownBlock ParseTableBlock(
            string[] lines,
            ref int i,
            int sepLineIdx,
            List<AiTableAlignment> sepAligns,
            bool isStreamingHeaderOnly,
            bool isStreaming)
        {
            AiMarkdownBlock tb = new AiMarkdownBlock();
            tb.Kind = AiMarkdownBlockKind.Table;
            tb.TableHasHeader = true;

            string[] headerCells = SplitTableRow(lines[i]);
            int colCount = headerCells.Length;
            if (sepAligns != null && sepAligns.Count > colCount)
                colCount = sepAligns.Count;
            if (colCount <= 0)
            {
                i = sepLineIdx + 1;
                return tb;
            }

            tb.TableRows.Add(NormalizeRowWidth(headerCells, colCount));
            for (int c = 0; c < colCount; c++)
            {
                tb.TableAlignments.Add((sepAligns != null && c < sepAligns.Count) ? sepAligns[c] : AiTableAlignment.Left);
            }

            i = sepLineIdx + 1;
            if (isStreamingHeaderOnly)
                return tb;

            while (i < lines.Length)
            {
                string cur = lines[i];
                string curTrim = cur.Trim();
                if (curTrim.Length == 0)
                    break;
                if (curTrim.StartsWith("```") || curTrim.StartsWith(">") || HeadingRegex.IsMatch(cur))
                    break;
                if (HrRegex.IsMatch(cur) && !HasUnescapedTablePipe(cur))
                    break;
                if (!IsTableRowCandidate(cur, colCount))
                    break;

                // Skip accidental duplicate separator rows inside body
                List<AiTableAlignment> dupSep;
                if (TryParseTableSeparator(cur, out dupSep))
                {
                    i++;
                    continue;
                }

                // Skip half-typed trailing separator fragment during streaming
                if (isStreaming && i == lines.Length - 1 && StreamingPartialSepRegex.IsMatch(curTrim))
                {
                    i++;
                    break;
                }

                string[] rowCells = SplitTableRow(cur);
                if (rowCells.Length == 0)
                {
                    i++;
                    continue;
                }

                // If row has more columns than header, only widen when non-empty extra cells exist
                int effectiveLen = rowCells.Length;
                while (effectiveLen > colCount && string.IsNullOrWhiteSpace(rowCells[effectiveLen - 1]))
                    effectiveLen--;

                if (effectiveLen > colCount)
                {
                    colCount = effectiveLen;
                    for (int r = 0; r < tb.TableRows.Count; r++)
                        tb.TableRows[r] = NormalizeRowWidth(tb.TableRows[r], colCount);
                    while (tb.TableAlignments.Count < colCount)
                        tb.TableAlignments.Add(AiTableAlignment.Left);
                }

                tb.TableRows.Add(NormalizeRowWidth(rowCells, colCount));
                i++;
            }

            return tb;
        }

        private static string[] NormalizeRowWidth(string[] row, int targetCols)
        {
            if (row != null && row.Length == targetCols)
                return row;
            string[] norm = new string[targetCols];
            for (int c = 0; c < targetCols; c++)
                norm[c] = (row != null && c < row.Length && row[c] != null) ? row[c] : "";
            return norm;
        }

        private static string[] SplitTableRow(string line)
        {
            string[] raw = SplitTableRowRaw(line);
            for (int i = 0; i < raw.Length; i++)
            {
                string cell = NormalizeHtmlFragments(raw[i] ?? "").Trim();
                raw[i] = UnescapeTableCell(cell);
            }
            return raw;
        }

        private static string[] SplitTableRowRaw(string line)
        {
            string s = (line ?? "").Trim();
            if (s.Length == 0)
                return new string[0];

            // Strip single leading unescaped pipe
            if (s[0] == '|' || s[0] == '｜')
                s = s.Substring(1);

            // Strip single trailing unescaped pipe
            if (s.Length > 0 && (s[s.Length - 1] == '|' || s[s.Length - 1] == '｜'))
            {
                int backslashes = 0;
                for (int k = s.Length - 2; k >= 0 && s[k] == '\\'; k--)
                    backslashes++;
                if ((backslashes % 2) == 0)
                    s = s.Substring(0, s.Length - 1);
            }

            List<string> cells = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inCode = false;

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char next = s[i + 1];
                    if (next == '|' || next == '｜')
                    {
                        cur.Append('\\').Append(next);
                        i++;
                        continue;
                    }
                }
                if (c == '`')
                {
                    inCode = !inCode;
                    cur.Append(c);
                    continue;
                }
                if (!inCode && (c == '|' || c == '｜'))
                {
                    cells.Add(cur.ToString());
                    cur.Length = 0;
                    continue;
                }
                cur.Append(c);
            }
            cells.Add(cur.ToString());
            return cells.ToArray();
        }

        private static string UnescapeTableCell(string cell)
        {
            if (string.IsNullOrEmpty(cell) || cell.IndexOf('\\') < 0)
                return cell ?? "";
            return cell.Replace("\\|", "|").Replace("\\｜", "｜");
        }
    }
}
