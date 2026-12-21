using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Toolbox.AI
{
    public sealed class AiSavedStep
    {
        public string ToolName { get; set; }
        public string Label { get; set; }
        public string ArgsSummary { get; set; }
        public string Summary { get; set; }
        public bool Success { get; set; }
        public long DurationMs { get; set; }
        public string ScreenshotPath { get; set; }
        public string OutputFolder { get; set; }
        public string ReportPath { get; set; }
        public string NavigateKey { get; set; }
        public string TargetTaskId { get; set; }

        public AiSavedStep()
        {
            ToolName = "";
            Label = "";
            ArgsSummary = "";
            Summary = "";
            Success = true;
            ScreenshotPath = "";
            OutputFolder = "";
            ReportPath = "";
            NavigateKey = "";
            TargetTaskId = "";
        }

        public AiSavedStep Clone()
        {
            return new AiSavedStep
            {
                ToolName = ToolName ?? "",
                Label = Label ?? "",
                ArgsSummary = ArgsSummary ?? "",
                Summary = Summary ?? "",
                Success = Success,
                DurationMs = DurationMs,
                ScreenshotPath = ScreenshotPath ?? "",
                OutputFolder = OutputFolder ?? "",
                ReportPath = ReportPath ?? "",
                NavigateKey = NavigateKey ?? "",
                TargetTaskId = TargetTaskId ?? ""
            };
        }
    }

    public sealed class AiSavedTurn
    {
        public string Id { get; set; }
        public string Role { get; set; }
        public string UserText { get; set; }
        public List<string> AttachmentNames { get; set; }
        public string ThinkingContent { get; set; }
        public long ThinkingDurationMs { get; set; }
        public List<AiSavedStep> Steps { get; set; }
        public string ReplyMarkdown { get; set; }
        public bool IsError { get; set; }
        public string NavigateKey { get; set; }
        public string TargetTaskId { get; set; }
        public string OutputFolder { get; set; }
        public string ReportPath { get; set; }
        public List<string> PreviewPaths { get; set; }
        public string TimestampUtc { get; set; }

        public AiSavedTurn()
        {
            Id = Guid.NewGuid().ToString("N");
            Role = "assistant";
            UserText = "";
            AttachmentNames = new List<string>();
            ThinkingContent = "";
            Steps = new List<AiSavedStep>();
            ReplyMarkdown = "";
            NavigateKey = "";
            TargetTaskId = "";
            OutputFolder = "";
            ReportPath = "";
            PreviewPaths = new List<string>();
            TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }

        public AiSavedTurn Clone()
        {
            AiSavedTurn copy = new AiSavedTurn
            {
                Id = Id ?? "",
                Role = Role ?? "assistant",
                UserText = UserText ?? "",
                AttachmentNames = AttachmentNames != null ? new List<string>(AttachmentNames) : new List<string>(),
                ThinkingContent = ThinkingContent ?? "",
                ThinkingDurationMs = ThinkingDurationMs,
                Steps = new List<AiSavedStep>(),
                ReplyMarkdown = ReplyMarkdown ?? "",
                IsError = IsError,
                NavigateKey = NavigateKey ?? "",
                TargetTaskId = TargetTaskId ?? "",
                OutputFolder = OutputFolder ?? "",
                ReportPath = ReportPath ?? "",
                PreviewPaths = PreviewPaths != null ? new List<string>(PreviewPaths) : new List<string>(),
                TimestampUtc = TimestampUtc ?? ""
            };
            if (Steps != null)
            {
                for (int i = 0; i < Steps.Count; i++)
                {
                    if (Steps[i] != null) copy.Steps.Add(Steps[i].Clone());
                }
            }
            return copy;
        }
    }

    public sealed class AiSavedApiMessage
    {
        public string Role { get; set; }
        public string Content { get; set; }

        public AiSavedApiMessage()
        {
            Role = "";
            Content = "";
        }

        public AiSavedApiMessage(string role, string content)
        {
            Role = role ?? "";
            Content = content ?? "";
        }

        public AiSavedApiMessage Clone()
        {
            return new AiSavedApiMessage(Role, Content);
        }
    }

    public sealed class AiSavedConversation
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string CreatedUtc { get; set; }
        public string UpdatedUtc { get; set; }
        public List<AiSavedTurn> Turns { get; set; }
        public List<AiSavedApiMessage> ApiHistory { get; set; }

        public AiSavedConversation()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "新对话";
            string now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            CreatedUtc = now;
            UpdatedUtc = now;
            Turns = new List<AiSavedTurn>();
            ApiHistory = new List<AiSavedApiMessage>();
        }

        public int MessageCount
        {
            get { return Turns != null ? Turns.Count : 0; }
        }

        public DateTime GetUpdatedLocalTime()
        {
            DateTime parsed;
            if (!string.IsNullOrWhiteSpace(UpdatedUtc)
                && DateTime.TryParse(UpdatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.ToLocalTime();
            }
            return DateTime.Now;
        }

        public string FormatRelativeTime()
        {
            DateTime local = GetUpdatedLocalTime();
            TimeSpan span = DateTime.Now - local;
            if (span.TotalSeconds < 60 && span.TotalSeconds >= -5)
                return "刚刚";
            if (span.TotalMinutes < 60 && span.TotalMinutes >= 1)
                return ((int)span.TotalMinutes) + " 分钟前";
            if (local.Date == DateTime.Now.Date)
                return local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == DateTime.Now.Date.AddDays(-1))
                return "昨天 " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Year == DateTime.Now.Year)
                return local.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public AiSavedConversation Clone()
        {
            AiSavedConversation c = new AiSavedConversation
            {
                Id = Id ?? "",
                Title = Title ?? "新对话",
                CreatedUtc = CreatedUtc ?? "",
                UpdatedUtc = UpdatedUtc ?? "",
                Turns = new List<AiSavedTurn>(),
                ApiHistory = new List<AiSavedApiMessage>()
            };
            if (Turns != null)
            {
                for (int i = 0; i < Turns.Count; i++)
                {
                    if (Turns[i] != null) c.Turns.Add(Turns[i].Clone());
                }
            }
            if (ApiHistory != null)
            {
                for (int i = 0; i < ApiHistory.Count; i++)
                {
                    if (ApiHistory[i] != null) c.ApiHistory.Add(ApiHistory[i].Clone());
                }
            }
            return c;
        }
    }

    /// <summary>
    /// Thread-safe atomic JSON store for persistent AI conversations (max 60 conversations).
    /// Saved under %LocalAppData%\WangStudio\Toolbox10\ai_conversations.json (respecting TOOLBOX_CONFIG_DIR / TOOLBOX_LOCALAPPDATA).
    /// </summary>
    public sealed class AiConversationStore
    {
        public const int MaxConversations = 60;
        public const string StoreFileName = "ai_conversations.json";

        private sealed class StoreFilePayload
        {
            public int SchemaVersion { get; set; }
            public string LastActiveConversationId { get; set; }
            public List<AiSavedConversation> Conversations { get; set; }

            public StoreFilePayload()
            {
                SchemaVersion = 1;
                LastActiveConversationId = "";
                Conversations = new List<AiSavedConversation>();
            }
        }

        private static readonly object DefaultLock = new object();
        private static AiConversationStore _default;

        public static AiConversationStore Default
        {
            get
            {
                if (_default == null)
                {
                    lock (DefaultLock)
                    {
                        if (_default == null)
                            _default = new AiConversationStore(DefaultPath);
                    }
                }
                return _default;
            }
        }

        public static string DefaultPath
        {
            get
            {
                string explicitDir = Environment.GetEnvironmentVariable("TOOLBOX_CONFIG_DIR");
                if (string.IsNullOrWhiteSpace(explicitDir))
                    explicitDir = Environment.GetEnvironmentVariable("TOOLBOX70_CONFIG_DIR");
                if (!string.IsNullOrWhiteSpace(explicitDir))
                    return Path.Combine(explicitDir.Trim(), StoreFileName);

                string localOverride = Environment.GetEnvironmentVariable("TOOLBOX_LOCALAPPDATA");
                if (string.IsNullOrWhiteSpace(localOverride))
                    localOverride = Environment.GetEnvironmentVariable("TOOLBOX70_LOCALAPPDATA");
                string localRoot = !string.IsNullOrWhiteSpace(localOverride)
                    ? localOverride.Trim()
                    : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localRoot, "WangStudio", "Toolbox10", StoreFileName);
            }
        }

        private readonly object _sync = new object();
        private readonly string _filePath;
        private StoreFilePayload _data;

        public event Action Changed;

        public string FilePath { get { return _filePath; } }

        public AiConversationStore()
            : this(DefaultPath)
        {
        }

        public AiConversationStore(string filePath)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath;
            _data = LoadInternal();
        }

        public string LastActiveConversationId
        {
            get
            {
                lock (_sync) { return _data.LastActiveConversationId ?? ""; }
            }
        }

        public void Reload()
        {
            lock (_sync)
            {
                _data = LoadInternal();
            }
            RaiseChanged();
        }

        public List<AiSavedConversation> ListConversations(string searchQuery = null)
        {
            string q = (searchQuery ?? "").Trim().ToLowerInvariant();
            List<AiSavedConversation> result = new List<AiSavedConversation>();
            lock (_sync)
            {
                for (int i = 0; i < _data.Conversations.Count; i++)
                {
                    AiSavedConversation conv = _data.Conversations[i];
                    if (conv == null) continue;
                    if (q.Length > 0 && !MatchesSearch(conv, q)) continue;
                    result.Add(conv.Clone());
                }
            }
            result.Sort(delegate(AiSavedConversation a, AiSavedConversation b)
            {
                return string.CompareOrdinal(b.UpdatedUtc ?? "", a.UpdatedUtc ?? "");
            });
            return result;
        }

        public AiSavedConversation GetConversation(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            lock (_sync)
            {
                for (int i = 0; i < _data.Conversations.Count; i++)
                {
                    if (string.Equals(_data.Conversations[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        return _data.Conversations[i].Clone();
                }
            }
            return null;
        }

        public AiSavedConversation GetMostRecentNonEmpty()
        {
            lock (_sync)
            {
                if (!string.IsNullOrWhiteSpace(_data.LastActiveConversationId))
                {
                    for (int i = 0; i < _data.Conversations.Count; i++)
                    {
                        AiSavedConversation c = _data.Conversations[i];
                        if (c != null && string.Equals(c.Id, _data.LastActiveConversationId, StringComparison.OrdinalIgnoreCase) && c.Turns != null && c.Turns.Count > 0)
                            return c.Clone();
                    }
                }

                AiSavedConversation best = null;
                for (int i = 0; i < _data.Conversations.Count; i++)
                {
                    AiSavedConversation c = _data.Conversations[i];
                    if (c == null || c.Turns == null || c.Turns.Count == 0) continue;
                    if (best == null || string.CompareOrdinal(c.UpdatedUtc ?? "", best.UpdatedUtc ?? "") > 0)
                        best = c;
                }
                return best != null ? best.Clone() : null;
            }
        }

        public void SetLastActiveConversationId(string id)
        {
            lock (_sync)
            {
                _data.LastActiveConversationId = id ?? "";
                SaveInternal(_data);
            }
        }

        public void SaveConversation(AiSavedConversation conversation, bool markAsLastActive = true)
        {
            if (conversation == null || string.IsNullOrWhiteSpace(conversation.Id))
                return;
            if (conversation.Turns == null || conversation.Turns.Count == 0)
                return;

            AiSavedConversation copy = conversation.Clone();
            if (string.IsNullOrWhiteSpace(copy.Title) || copy.Title == "新对话")
                copy.Title = GenerateTitleFromTurns(copy.Turns);
            if (string.IsNullOrWhiteSpace(copy.CreatedUtc))
                copy.CreatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            copy.UpdatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            lock (_sync)
            {
                int existingIdx = -1;
                for (int i = 0; i < _data.Conversations.Count; i++)
                {
                    if (string.Equals(_data.Conversations[i].Id, copy.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIdx = i;
                        break;
                    }
                }
                if (existingIdx >= 0)
                    _data.Conversations.RemoveAt(existingIdx);

                _data.Conversations.Insert(0, copy);

                // Sort newest-first and cap at MaxConversations (60)
                _data.Conversations.Sort(delegate(AiSavedConversation a, AiSavedConversation b)
                {
                    return string.CompareOrdinal(b.UpdatedUtc ?? "", a.UpdatedUtc ?? "");
                });
                while (_data.Conversations.Count > MaxConversations)
                    _data.Conversations.RemoveAt(_data.Conversations.Count - 1);

                if (markAsLastActive)
                    _data.LastActiveConversationId = copy.Id;

                SaveInternal(_data);
            }
            RaiseChanged();
        }

        public bool DeleteConversation(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            bool removed = false;
            lock (_sync)
            {
                int before = _data.Conversations.Count;
                for (int i = _data.Conversations.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_data.Conversations[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        _data.Conversations.RemoveAt(i);
                }
                removed = _data.Conversations.Count != before;
                if (removed)
                {
                    if (string.Equals(_data.LastActiveConversationId, id, StringComparison.OrdinalIgnoreCase))
                        _data.LastActiveConversationId = _data.Conversations.Count > 0 ? _data.Conversations[0].Id : "";
                    SaveInternal(_data);
                }
            }
            if (removed) RaiseChanged();
            return removed;
        }

        public static string GenerateTitle(string firstUserPrompt)
        {
            string s = (firstUserPrompt ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length == 0) return "新对话";
            if (s.Length > 18) return s.Substring(0, 18) + "…";
            return s;
        }

        private static string GenerateTitleFromTurns(List<AiSavedTurn> turns)
        {
            if (turns == null) return "新对话";
            for (int i = 0; i < turns.Count; i++)
            {
                AiSavedTurn t = turns[i];
                if (t != null && !string.IsNullOrWhiteSpace(t.UserText))
                    return GenerateTitle(t.UserText);
            }
            return "新对话";
        }

        private static bool MatchesSearch(AiSavedConversation conv, string lowerQuery)
        {
            if ((conv.Title ?? "").ToLowerInvariant().Contains(lowerQuery))
                return true;
            if (conv.Turns != null)
            {
                for (int i = 0; i < conv.Turns.Count; i++)
                {
                    AiSavedTurn t = conv.Turns[i];
                    if (t == null) continue;
                    if ((t.UserText ?? "").ToLowerInvariant().Contains(lowerQuery))
                        return true;
                    if ((t.ReplyMarkdown ?? "").ToLowerInvariant().Contains(lowerQuery))
                        return true;
                }
            }
            return false;
        }

        private StoreFilePayload LoadInternal()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    TryMigrateFromLegacyPath(_filePath);
                }
                if (!File.Exists(_filePath))
                    return new StoreFilePayload();
                string json = File.ReadAllText(_filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return new StoreFilePayload();
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                StoreFilePayload parsed = ser.Deserialize<StoreFilePayload>(json);
                if (parsed == null)
                    return new StoreFilePayload();
                if (parsed.Conversations == null)
                    parsed.Conversations = new List<AiSavedConversation>();
                return parsed;
            }
            catch
            {
                return new StoreFilePayload();
            }
        }

        private static void TryMigrateFromLegacyPath(string targetPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(targetPath)) return;
                string targetDir = Path.GetDirectoryName(targetPath);
                if (string.IsNullOrWhiteSpace(targetDir)) return;
                string dirName = Path.GetFileName(targetDir);
                if (!string.Equals(dirName, "Toolbox10", StringComparison.OrdinalIgnoreCase)) return;
                string companyDir = Path.GetDirectoryName(targetDir);
                if (string.IsNullOrWhiteSpace(companyDir)) return;
                string legacyPath = Path.Combine(companyDir, "Toolbox7", StoreFileName);
                if (!File.Exists(legacyPath)) return;
                Directory.CreateDirectory(targetDir);
                File.Copy(legacyPath, targetPath, false);
            }
            catch
            {
            }
        }

        private void SaveInternal(StoreFilePayload data)
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                string json = ser.Serialize(data);
                string tmp = _filePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_filePath))
                {
                    try
                    {
                        File.Replace(tmp, _filePath, null, true);
                        return;
                    }
                    catch
                    {
                        File.Delete(_filePath);
                    }
                }
                File.Move(tmp, _filePath);
            }
            catch
            {
            }
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }
    }
}
