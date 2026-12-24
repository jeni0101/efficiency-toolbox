using System;
using System.Collections.Generic;

namespace Toolbox.Core
{
    public sealed class HelpExamplePair
    {
        public string LeftLabel { get; set; }
        public string LeftValue { get; set; }
        public string RightLabel { get; set; }
        public string RightValue { get; set; }
        public bool HighlightRight { get; set; }

        public HelpExamplePair()
        {
            LeftLabel = "";
            LeftValue = "";
            RightLabel = "";
            RightValue = "";
            HighlightRight = true;
        }

        public HelpExamplePair(string leftLabel, string leftValue, string rightLabel, string rightValue, bool highlightRight)
        {
            LeftLabel = leftLabel ?? "";
            LeftValue = leftValue ?? "";
            RightLabel = rightLabel ?? "";
            RightValue = rightValue ?? "";
            HighlightRight = highlightRight;
        }
    }

    public sealed class HelpKeyValueItem
    {
        public string Key { get; set; }
        public string Value { get; set; }

        public HelpKeyValueItem()
        {
            Key = "";
            Value = "";
        }

        public HelpKeyValueItem(string key, string value)
        {
            Key = key ?? "";
            Value = value ?? "";
        }
    }

    public sealed class HelpExampleCard
    {
        public string Kind { get; set; } // "flow", "spec", "shortcuts", "code"
        public string Caption { get; set; }
        public HelpExamplePair Flow { get; set; }
        public List<HelpKeyValueItem> Items { get; set; }
        public string CodeText { get; set; }

        public HelpExampleCard()
        {
            Kind = "spec";
            Caption = "";
            Items = new List<HelpKeyValueItem>();
            CodeText = "";
        }

        public static HelpExampleCard CreateFlow(string leftLabel, string leftValue, string rightLabel, string rightValue, bool highlightRight)
        {
            HelpExampleCard card = new HelpExampleCard();
            card.Kind = "flow";
            card.Flow = new HelpExamplePair(leftLabel, leftValue, rightLabel, rightValue, highlightRight);
            return card;
        }

        public static HelpExampleCard CreateSpec(string caption, params HelpKeyValueItem[] items)
        {
            HelpExampleCard card = new HelpExampleCard();
            card.Kind = "spec";
            card.Caption = caption ?? "";
            if (items != null)
                card.Items.AddRange(items);
            return card;
        }

        public static HelpExampleCard CreateShortcuts(string caption, params HelpKeyValueItem[] items)
        {
            HelpExampleCard card = new HelpExampleCard();
            card.Kind = "shortcuts";
            card.Caption = caption ?? "";
            if (items != null)
                card.Items.AddRange(items);
            return card;
        }

        public static HelpExampleCard CreateCode(string caption, string codeText)
        {
            HelpExampleCard card = new HelpExampleCard();
            card.Kind = "code";
            card.Caption = caption ?? "";
            card.CodeText = codeText ?? "";
            return card;
        }
    }

    public sealed class HelpDetailSection
    {
        public string Heading { get; set; }
        public List<string> Bullets { get; set; }
        public string CodeBlock { get; set; }

        public HelpDetailSection()
        {
            Heading = "";
            Bullets = new List<string>();
            CodeBlock = "";
        }

        public HelpDetailSection(string heading, params string[] bullets)
        {
            Heading = heading ?? "";
            Bullets = new List<string>();
            if (bullets != null)
                Bullets.AddRange(bullets);
            CodeBlock = "";
        }
    }

    public sealed class HelpTopic
    {
        public string Id { get; set; }
        public string CategoryId { get; set; }
        public string CategoryTitle { get; set; }
        public string Title { get; set; }
        public string Summary { get; set; }
        public string PluginKey { get; set; }
        public int Order { get; set; }
        public List<string> Keywords { get; set; }
        public List<string> Steps { get; set; }
        public List<HelpExampleCard> Examples { get; set; }
        public string Note { get; set; }
        public List<HelpDetailSection> DetailSections { get; set; }
        public List<string> RelatedTopicIds { get; set; }
        public bool IsExternal { get; set; }

        public HelpTopic()
        {
            Id = "";
            CategoryId = "";
            CategoryTitle = "";
            Title = "";
            Summary = "";
            PluginKey = "";
            Order = 100;
            Keywords = new List<string>();
            Steps = new List<string>();
            Examples = new List<HelpExampleCard>();
            Note = "";
            DetailSections = new List<HelpDetailSection>();
            RelatedTopicIds = new List<string>();
        }

        public string BreadcrumbText
        {
            get
            {
                if (string.IsNullOrWhiteSpace(CategoryTitle))
                    return "工具箱帮助";
                return "工具箱帮助  /  " + CategoryTitle;
            }
        }
    }

    public sealed class HelpCategoryGroup
    {
        public string CategoryId { get; set; }
        public string Title { get; set; }
        public int Order { get; set; }
        public List<HelpTopic> Topics { get; set; }

        public HelpCategoryGroup()
        {
            CategoryId = "";
            Title = "";
            Order = 100;
            Topics = new List<HelpTopic>();
        }
    }

    public sealed class HelpSearchHit
    {
        public HelpTopic Topic { get; set; }
        public int Score { get; set; }
        public string Snippet { get; set; }
    }

    /// <summary>
    /// 离线结构化中文帮助主题库。
    /// 汇总原 使用说明.txt / 说明.txt 全部知识并支持外部插件动态注册帮助主题。
    /// </summary>
    public static class HelpCatalog
    {
        public const string TopicQuickStart = "quickstart";
        public const string TopicEnvAndCli = "env-and-cli";
        public const string TopicHomeAi = "home";
        public const string TopicAiConfig = "ai-config";
        public const string TopicExtractorOverview = "art";
        public const string TopicExtractorEdit = "art-edit";
        public const string TopicExtractorLogo = "art-logo";
        public const string TopicSerialNextBatch = "serial-next-batch";
        public const string TopicSerialPerBox = "serial-per-box";
        public const string TopicSerialEncoding = "serial-encoding";
        public const string TopicSerialDiecut = "serial-diecut";
        public const string TopicProofOverview = "proof";
        public const string TopicProofModes = "proof-modes";
        public const string TopicProofReport = "proof-report";
        public const string TopicDielineOverview = "dieline";
        public const string TopicTabsSplit = "tabs-split";
        public const string TopicSettingsGuide = "settings-plugins";
        public const string TopicPluginsGuide = "plugins-guide";
        public const string TopicShortcuts = "shortcuts";

        private static readonly object Sync = new object();
        private static readonly List<HelpTopic> Topics = new List<HelpTopic>();
        private static readonly Dictionary<string, HelpTopic> ById = new Dictionary<string, HelpTopic>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> PluginDefaultTopic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> CategoryOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        public static event Action CatalogChanged;

        private static void EnsureInitialized()
        {
            if (_initialized)
                return;
            lock (Sync)
            {
                if (_initialized)
                    return;
                InitCategoryOrders();
                BuildBuiltInTopics();
                _initialized = true;
            }
        }

        private static void InitCategoryOrders()
        {
            CategoryOrder["getting-started"] = 10;
            CategoryOrder["home"] = 20;
            CategoryOrder["art"] = 30;
            CategoryOrder["sn"] = 40;
            CategoryOrder["proof"] = 50;
            CategoryOrder["dieline"] = 55;
            CategoryOrder["workspace"] = 60;
            CategoryOrder["settings"] = 70;
            CategoryOrder["shortcuts"] = 80;
            CategoryOrder["external"] = 90;
        }

        private static void AddBuiltIn(HelpTopic topic)
        {
            if (topic == null || string.IsNullOrWhiteSpace(topic.Id))
                return;
            Topics.Add(topic);
            ById[topic.Id] = topic;
        }

        public static void RegisterTopic(HelpTopic topic, bool setAsPluginDefault)
        {
            if (topic == null || string.IsNullOrWhiteSpace(topic.Id))
                return;
            EnsureInitialized();
            lock (Sync)
            {
                if (string.IsNullOrWhiteSpace(topic.CategoryId))
                    topic.CategoryId = string.IsNullOrWhiteSpace(topic.PluginKey) ? "external" : topic.PluginKey;
                if (string.IsNullOrWhiteSpace(topic.CategoryTitle))
                    topic.CategoryTitle = "扩展插件";

                HelpTopic existing;
                if (ById.TryGetValue(topic.Id, out existing))
                {
                    int idx = Topics.IndexOf(existing);
                    if (idx >= 0)
                        Topics[idx] = topic;
                    else
                        Topics.Add(topic);
                }
                else
                {
                    Topics.Add(topic);
                }
                ById[topic.Id] = topic;

                if (setAsPluginDefault && !string.IsNullOrWhiteSpace(topic.PluginKey))
                    PluginDefaultTopic[topic.PluginKey] = topic.Id;
            }
            RaiseChanged();
        }

        public static void RegisterTopics(IEnumerable<HelpTopic> topics, string pluginKey, string defaultTopicId)
        {
            if (topics == null)
                return;
            EnsureInitialized();
            bool any = false;
            lock (Sync)
            {
                foreach (HelpTopic t in topics)
                {
                    if (t == null || string.IsNullOrWhiteSpace(t.Id))
                        continue;
                    if (string.IsNullOrWhiteSpace(t.PluginKey) && !string.IsNullOrWhiteSpace(pluginKey))
                        t.PluginKey = pluginKey;
                    if (string.IsNullOrWhiteSpace(t.CategoryId))
                        t.CategoryId = "external";
                    if (string.IsNullOrWhiteSpace(t.CategoryTitle))
                        t.CategoryTitle = "扩展插件";

                    HelpTopic existing;
                    if (ById.TryGetValue(t.Id, out existing))
                    {
                        int idx = Topics.IndexOf(existing);
                        if (idx >= 0) Topics[idx] = t;
                        else Topics.Add(t);
                    }
                    else
                    {
                        Topics.Add(t);
                    }
                    ById[t.Id] = t;
                    any = true;
                }
                if (!string.IsNullOrWhiteSpace(pluginKey) && !string.IsNullOrWhiteSpace(defaultTopicId))
                    PluginDefaultTopic[pluginKey] = defaultTopicId;
            }
            if (any)
                RaiseChanged();
        }

        public static void UnregisterPluginTopics(string pluginKey)
        {
            if (string.IsNullOrWhiteSpace(pluginKey))
                return;
            EnsureInitialized();
            bool removed = false;
            lock (Sync)
            {
                for (int i = Topics.Count - 1; i >= 0; i--)
                {
                    if (Topics[i].IsExternal && string.Equals(Topics[i].PluginKey, pluginKey, StringComparison.OrdinalIgnoreCase))
                    {
                        ById.Remove(Topics[i].Id);
                        Topics.RemoveAt(i);
                        removed = true;
                    }
                }
                if (PluginDefaultTopic.Remove(pluginKey))
                    removed = true;
            }
            if (removed)
                RaiseChanged();
        }

        /// <summary>
        /// 将 PluginManager 中所有已加载插件通过 IToolPluginV2.GetHelpTopics() 声明的帮助主题同步至帮助目录。
        /// </summary>
        public static void SyncPluginTopics(PluginManager manager)
        {
            EnsureInitialized();
            if (manager == null)
                return;

            IList<IToolPlugin> plugins = manager.Plugins;
            if (plugins == null)
                return;

            bool changed = false;
            lock (Sync)
            {
                // Remove stale external topics before re-registering current plugin set
                for (int i = Topics.Count - 1; i >= 0; i--)
                {
                    if (Topics[i].IsExternal)
                    {
                        ById.Remove(Topics[i].Id);
                        Topics.RemoveAt(i);
                        changed = true;
                    }
                }

                for (int pIdx = 0; pIdx < plugins.Count; pIdx++)
                {
                    IToolPlugin plugin = plugins[pIdx];
                    IToolPluginV2 v2 = plugin as IToolPluginV2;
                    if (v2 == null)
                        continue;

                    PluginDescriptor desc = null;
                    IList<PluginHelpTopicRegistration> regs = null;
                    try
                    {
                        desc = plugin.Descriptor;
                        regs = v2.GetHelpTopics();
                    }
                    catch
                    {
                        continue;
                    }

                    if (regs == null || regs.Count == 0)
                        continue;

                    string pKey = desc != null ? (desc.Key ?? "") : "";
                    string pName = desc != null && !string.IsNullOrWhiteSpace(desc.Name) ? desc.Name : "扩展插件";
                    bool isExt = desc != null && desc.IsExternal;
                    string firstTopicId = null;

                    for (int tIdx = 0; tIdx < regs.Count; tIdx++)
                    {
                        PluginHelpTopicRegistration reg = regs[tIdx];
                        if (reg == null || string.IsNullOrWhiteSpace(reg.TopicId))
                            continue;

                        string topicId = reg.TopicId.Trim();
                        if (firstTopicId == null)
                            firstTopicId = topicId;

                        HelpTopic converted = new HelpTopic();
                        converted.Id = topicId;
                        converted.CategoryId = !string.IsNullOrWhiteSpace(pKey) ? ("plugin_" + pKey) : "external";
                        converted.CategoryTitle = !string.IsNullOrWhiteSpace(reg.Category) ? reg.Category.Trim() : pName;
                        converted.Title = !string.IsNullOrWhiteSpace(reg.Title) ? reg.Title.Trim() : pName;
                        converted.Summary = reg.Summary ?? "";
                        converted.PluginKey = pKey;
                        converted.Order = 200 + tIdx * 10;
                        converted.IsExternal = isExt || !ById.ContainsKey(topicId);
                        converted.Keywords = new List<string> { pName, pKey, converted.Title, converted.CategoryTitle };

                        if (reg.Steps != null)
                        {
                            for (int s = 0; s < reg.Steps.Count; s++)
                            {
                                if (!string.IsNullOrWhiteSpace(reg.Steps[s]))
                                    converted.Steps.Add(reg.Steps[s].Trim());
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(reg.ExampleContent))
                        {
                            string[] lines = reg.ExampleContent.Replace("\r\n", "\n").Split('\n');
                            List<HelpKeyValueItem> kvList = new List<HelpKeyValueItem>();
                            for (int l = 0; l < lines.Length; l++)
                            {
                                string ln = lines[l].Trim();
                                if (ln.Length == 0) continue;
                                int sep = ln.IndexOf('：');
                                if (sep < 0) sep = ln.IndexOf(':');
                                if (sep > 0 && sep < ln.Length - 1)
                                    kvList.Add(new HelpKeyValueItem(ln.Substring(0, sep).Trim(), ln.Substring(sep + 1).Trim()));
                                else
                                    kvList.Add(new HelpKeyValueItem("示例", ln));
                            }
                            if (kvList.Count > 0)
                                converted.Examples.Add(HelpExampleCard.CreateSpec(reg.ExampleTitle ?? "示例", kvList.ToArray()));
                        }

                        if (reg.RelatedTopicIds != null)
                        {
                            for (int r = 0; r < reg.RelatedTopicIds.Count; r++)
                            {
                                if (!string.IsNullOrWhiteSpace(reg.RelatedTopicIds[r]))
                                    converted.RelatedTopicIds.Add(reg.RelatedTopicIds[r].Trim());
                            }
                        }

                        // Only add or overwrite external topics; never clobber built-in canonical topics
                        HelpTopic existing;
                        if (ById.TryGetValue(topicId, out existing))
                        {
                            if (existing.IsExternal)
                            {
                                int pos = Topics.IndexOf(existing);
                                if (pos >= 0) Topics[pos] = converted;
                                ById[topicId] = converted;
                                changed = true;
                            }
                        }
                        else
                        {
                            Topics.Add(converted);
                            ById[topicId] = converted;
                            changed = true;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(pKey))
                    {
                        string preferred = desc != null && !string.IsNullOrWhiteSpace(desc.HelpTopicId)
                            ? desc.HelpTopicId.Trim()
                            : firstTopicId;
                        if (!string.IsNullOrWhiteSpace(preferred) && ById.ContainsKey(preferred))
                            PluginDefaultTopic[pKey] = preferred;
                    }
                }
            }

            if (changed)
                RaiseChanged();
        }

        private static void RaiseChanged()
        {
            Action handler = CatalogChanged;
            if (handler != null)
            {
                try { handler(); } catch { }
            }
        }

        public static IList<HelpTopic> GetAllTopics()
        {
            EnsureInitialized();
            lock (Sync)
            {
                return new List<HelpTopic>(Topics);
            }
        }

        public static IList<HelpCategoryGroup> GetCategoryGroups()
        {
            EnsureInitialized();
            lock (Sync)
            {
                Dictionary<string, HelpCategoryGroup> map = new Dictionary<string, HelpCategoryGroup>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Topics.Count; i++)
                {
                    HelpTopic t = Topics[i];
                    string cid = string.IsNullOrWhiteSpace(t.CategoryId) ? "external" : t.CategoryId;
                    HelpCategoryGroup grp;
                    if (!map.TryGetValue(cid, out grp))
                    {
                        int ord;
                        if (!CategoryOrder.TryGetValue(cid, out ord))
                            ord = t.IsExternal ? 95 : 85;
                        grp = new HelpCategoryGroup
                        {
                            CategoryId = cid,
                            Title = string.IsNullOrWhiteSpace(t.CategoryTitle) ? cid : t.CategoryTitle,
                            Order = ord
                        };
                        map[cid] = grp;
                    }
                    grp.Topics.Add(t);
                }

                List<HelpCategoryGroup> list = new List<HelpCategoryGroup>(map.Values);
                list.Sort(delegate(HelpCategoryGroup a, HelpCategoryGroup b)
                {
                    int c = a.Order.CompareTo(b.Order);
                    return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
                });
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].Topics.Sort(delegate(HelpTopic a, HelpTopic b)
                    {
                        int c = a.Order.CompareTo(b.Order);
                        return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
                    });
                }
                return list;
            }
        }

        public static HelpTopic GetTopic(string topicId)
        {
            EnsureInitialized();
            if (string.IsNullOrWhiteSpace(topicId))
                return null;
            string key = topicId.Trim();
            lock (Sync)
            {
                HelpTopic t;
                if (ById.TryGetValue(key, out t))
                    return t;
                string mapped;
                if (PluginDefaultTopic.TryGetValue(key, out mapped) && ById.TryGetValue(mapped, out t))
                    return t;
                return null;
            }
        }

        /// <summary>
        /// 将 topicId 或插件键（如 art / sn / serial / proof / home / settings / 插件 Key）解析到对应帮助主题。
        /// 供按 F1 或点击工具帮助入口时精确跳转。
        /// </summary>
        public static HelpTopic ResolveTopic(string topicIdOrPluginKey)
        {
            EnsureInitialized();
            if (string.IsNullOrWhiteSpace(topicIdOrPluginKey))
                return GetTopic(TopicQuickStart);

            string key = topicIdOrPluginKey.Trim();
            lock (Sync)
            {
                HelpTopic direct;
                if (ById.TryGetValue(key, out direct))
                    return direct;

                string mappedId;
                if (PluginDefaultTopic.TryGetValue(key, out mappedId) && ById.TryGetValue(mappedId, out direct))
                    return direct;

                string lower = key.ToLowerInvariant();
                if (lower == "quick-start" || lower == "start" || lower == "overview")
                    return ById[TopicQuickStart];
                if (lower == "home" || lower == "home-ai" || lower == "ai" || lower == "workbench")
                    return ById[TopicHomeAi];
                if (lower == "art" || lower == "extractor" || lower == "extractor-overview" || lower == "keyboard")
                    return ById[TopicExtractorOverview];
                if (lower == "extractor-edit" || lower == "art-edit")
                    return ById[TopicExtractorEdit];
                if (lower == "extractor-logo" || lower == "art-logo")
                    return ById[TopicExtractorLogo];
                if (lower == "sn" || lower == "serial" || lower == "barcode")
                    return ById[TopicSerialNextBatch];
                if (lower == "proof" || lower == "proof-overview" || lower == "compare" || lower == "diff")
                    return ById[TopicProofOverview];
                if (lower == "dieline" || lower == "dieline-overview" || lower == "box" || lower == "knife" || lower == "刀线" || lower == "盒型")
                    return ById[TopicDielineOverview];
                if (lower == "tabs" || lower == "split" || lower == "tabs-split" || lower == "workspace")
                    return ById[TopicTabsSplit];
                if (lower == "settings" || lower == "settings-guide" || lower == "settings-plugins" || lower == "config" || lower == "preferences")
                    return ById[TopicSettingsGuide];
                if (lower == "plugins" || lower == "plugin" || lower == "ext")
                    return ById[TopicPluginsGuide];
                if (lower == "shortcuts" || lower == "keys" || lower == "hotkeys")
                    return ById[TopicShortcuts];

                // Fallback: first topic belonging to matching pluginKey or categoryId
                for (int i = 0; i < Topics.Count; i++)
                {
                    HelpTopic t = Topics[i];
                    if (string.Equals(t.PluginKey, key, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(t.CategoryId, key, StringComparison.OrdinalIgnoreCase))
                        return t;
                }

                return ById.ContainsKey(TopicQuickStart) ? ById[TopicQuickStart] : (Topics.Count > 0 ? Topics[0] : null);
            }
        }

        public static List<HelpSearchHit> Search(string query)
        {
            EnsureInitialized();
            List<HelpSearchHit> hits = new List<HelpSearchHit>();
            string q = (query ?? "").Trim();

            lock (Sync)
            {
                if (string.IsNullOrEmpty(q))
                {
                    for (int i = 0; i < Topics.Count; i++)
                    {
                        hits.Add(new HelpSearchHit
                        {
                            Topic = Topics[i],
                            Score = 1,
                            Snippet = Topics[i].Summary
                        });
                    }
                    return hits;
                }

                string[] terms = q.Split(new char[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < Topics.Count; i++)
                {
                    HelpTopic t = Topics[i];
                    int score = 0;
                    string snippet = t.Summary;
                    bool allMatched = true;

                    for (int k = 0; k < terms.Length; k++)
                    {
                        string term = terms[k];
                        int termScore = ScoreTerm(t, term, ref snippet);
                        if (termScore <= 0)
                        {
                            allMatched = false;
                            break;
                        }
                        score += termScore;
                    }

                    if (allMatched && score > 0)
                    {
                        hits.Add(new HelpSearchHit
                        {
                            Topic = t,
                            Score = score,
                            Snippet = snippet
                        });
                    }
                }
            }

            hits.Sort(delegate(HelpSearchHit a, HelpSearchHit b)
            {
                int c = b.Score.CompareTo(a.Score);
                if (c != 0) return c;
                return a.Topic.Order.CompareTo(b.Topic.Order);
            });
            return hits;
        }

        private static int ScoreTerm(HelpTopic t, string term, ref string snippet)
        {
            int s = 0;
            if (ContainsCI(t.Title, term))
                s += 100;
            if (ContainsCI(t.CategoryTitle, term))
                s += 45;
            if (ContainsCI(t.Id, term) || ContainsCI(t.PluginKey, term))
                s += 35;

            if (t.Keywords != null)
            {
                for (int i = 0; i < t.Keywords.Count; i++)
                {
                    if (ContainsCI(t.Keywords[i], term))
                    {
                        s += 60;
                        break;
                    }
                }
            }

            if (ContainsCI(t.Summary, term))
            {
                s += 30;
                snippet = t.Summary;
            }

            if (t.Steps != null)
            {
                for (int i = 0; i < t.Steps.Count; i++)
                {
                    if (ContainsCI(t.Steps[i], term))
                    {
                        s += 25;
                        if (string.IsNullOrEmpty(snippet) || snippet == t.Summary)
                            snippet = (i + 1) + ". " + t.Steps[i];
                        break;
                    }
                }
            }

            if (ContainsCI(t.Note, term))
            {
                s += 18;
                if (string.IsNullOrEmpty(snippet) || snippet == t.Summary)
                    snippet = t.Note;
            }

            if (t.Examples != null)
            {
                for (int i = 0; i < t.Examples.Count; i++)
                {
                    HelpExampleCard ex = t.Examples[i];
                    if (ex == null) continue;
                    if (ContainsCI(ex.Caption, term) || ContainsCI(ex.CodeText, term))
                        s += 15;
                    if (ex.Flow != null && (ContainsCI(ex.Flow.LeftLabel, term) || ContainsCI(ex.Flow.LeftValue, term)
                        || ContainsCI(ex.Flow.RightLabel, term) || ContainsCI(ex.Flow.RightValue, term)))
                        s += 15;
                    if (ex.Items != null)
                    {
                        for (int j = 0; j < ex.Items.Count; j++)
                        {
                            if (ContainsCI(ex.Items[j].Key, term) || ContainsCI(ex.Items[j].Value, term))
                            {
                                s += 15;
                                if (snippet == t.Summary)
                                    snippet = ex.Items[j].Key + "：" + ex.Items[j].Value;
                                break;
                            }
                        }
                    }
                }
            }

            if (t.DetailSections != null)
            {
                for (int i = 0; i < t.DetailSections.Count; i++)
                {
                    HelpDetailSection sec = t.DetailSections[i];
                    if (sec == null) continue;
                    if (ContainsCI(sec.Heading, term))
                        s += 20;
                    if (sec.Bullets != null)
                    {
                        for (int j = 0; j < sec.Bullets.Count; j++)
                        {
                            if (ContainsCI(sec.Bullets[j], term))
                            {
                                s += 12;
                                if (snippet == t.Summary)
                                    snippet = Truncate(sec.Bullets[j], 66);
                                break;
                            }
                        }
                    }
                    if (ContainsCI(sec.CodeBlock, term))
                        s += 10;
                }
            }

            return s;
        }

        private static bool ContainsCI(string source, string term)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(term))
                return false;
            return source.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen)
                return s ?? "";
            return s.Substring(0, maxLen - 1) + "…";
        }

        private static void BuildBuiltInTopics()
        {
            PluginDefaultTopic["home"] = TopicHomeAi;
            PluginDefaultTopic["art"] = TopicExtractorOverview;
            PluginDefaultTopic["sn"] = TopicSerialNextBatch;
            PluginDefaultTopic["serial"] = TopicSerialNextBatch;
            PluginDefaultTopic["proof"] = TopicProofOverview;
            PluginDefaultTopic["dieline"] = TopicDielineOverview;
            PluginDefaultTopic["settings"] = TopicSettingsGuide;

            // ==================== 1. 快速上手 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicQuickStart,
                CategoryId = "getting-started",
                CategoryTitle = "快速上手",
                Title = "快速上手",
                Summary = "启动工具箱、选择内置模块与使用多任务标签工作流。",
                Order = 10,
                Keywords = new List<string> { "启动", "解压", "新手", "入门", "目录", "dll", "pdfium", "ocr" },
                Steps = new List<string>
                {
                    "完整解压发布包后双击「提效工具箱.exe」，保持全部 DLL、OCR、Plugins 与许可证目录在同级位置。",
                    "启动即为靠屏幕右侧的 360 DIP AI 窄窗，可在底部胶囊输入框直接下达中文指令，或单击右侧图标列进入文版提取、流水码、包装校验、包装刀线（窗口向左平滑展开）。",
                    "按 F1 查看当前上下文帮助（窄窗内暂显，工作区以独立标签页打开），按 Ctrl+K 快速搜索工具、命令与设置。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "内置核心模块（右侧 48 DIP 图标列）",
                        new HelpKeyValueItem("AI 首页", "Ctrl+1 · 右侧窄窗单页对话、自然语言指令预填与附件核对"),
                        new HelpKeyValueItem("文版提取", "Ctrl+2 · PDF 键位矢量提取、Logo 分离与手动校正"),
                        new HelpKeyValueItem("流水码", "Ctrl+3 · 批量条码生成、分箱排版与 CutContour 刀线"),
                        new HelpKeyValueItem("包装校验", "Ctrl+4 · 新旧 PDF/AI 像素、文字、矢量与 OCR 差异比对"),
                        new HelpKeyValueItem("包装刀线", "Ctrl+5 · 148 种盒型（含厂用双壁飞机盒与水口/实体锁槽/反压线）、盒型库与 DXF/SVG/PDF 导出")
                    )
                },
                Note = "工具箱所有本地运算均离线执行，不会修改原始 PDF / AI 文件，每次导出创建独立批次目录。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "完整解压与运行目录要求",
                        "运行环境要求 Windows 64 位与 .NET Framework 4.8。",
                        "请勿单独移动 提效工具箱.exe，务必保留同级目录下的 pdfium.dll、Microsoft.ML.OnnxRuntime.dll、提效工具箱.exe.config、OCR、Plugins 与许可证目录。",
                        "若开启包装校验 OCR 时提示加载失败，请确认本机已安装 Microsoft Visual C++ 2015–2022 x64 运行库。"
                    ),
                    new HelpDetailSection(
                        "右侧窄窗收展、镜像布局与版本配置迁移",
                        "提效工具箱 " + ToolboxIdentity.EditionLabel + " 默认启动为靠右悬浮的精简 AI 伴随窗，并支持一键切换至左侧镜像布局；打开任意工具时 AI 对话区常驻一侧、工作区平滑抽屉展开，收起抽屉时后台任务与状态完整保留。",
                        "1.x 版本共享独立配置目录（%LocalAppData%\\WangStudio\\Toolbox10\\），升级自动保留全部配置、加密 API Key 与自定义库；首次从旧版（7.0、6.0 Flash、5.0 或 4.8）升级启动时会自动原样备份并迁移。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicHomeAi, TopicTabsSplit, TopicEnvAndCli }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicEnvAndCli,
                CategoryId = "getting-started",
                CategoryTitle = "快速上手",
                Title = "运行环境与命令行批处理",
                Summary = "PDFium / ZXing / PP-OCRv4 组件说明以及文版提取命令行批处理参数。",
                Order = 20,
                Keywords = new List<string> { "命令行", "batch", "cli", "powershell", "pdfium", "zxing", "onnx", "返回值", "许可证" },
                Steps = new List<string>
                {
                    "在 PowerShell 中调用 提效工具箱.exe --batch 并传入输出目录、倍率与目标路径。",
                    "也可直接将 PDF 文件或文件夹拖到 提效工具箱.exe 图标上按默认配置自动批处理。",
                    "根据进程返回值判断批次结果：0 表示完成，非 0 表示存在未识别或参数错误。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateCode(
                        "PowerShell 批处理示例",
                        "& \".\\提效工具箱.exe\" --batch \"--out=E:\\键帽成品\" --page=0 --scale=20 \"E:\\文版\" | Out-String"
                    )
                },
                Note = "文件夹模式仅读取本层 PDF；默认输出到工具同级「输出」目录，原 PDF 始终只读。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "命令行参数说明",
                        "--page=0 自动筛选键盘页，正整数指定具体页码。",
                        "--scale 可设 1 至 20 的整数倍率（默认 20）；--raw 关闭分段描边平滑拟合。",
                        "--style=0 自动匹配，1 黑底白字，2 透明黑字，3 透明白字，4 白底黑字。",
                        "--folders 为每份 PDF 各建独立子目录；--positions 另存 Logo 坐标 TXT；--keep-logo 保留标志在键位图并关闭单独导出。",
                        "返回值：0 全部完成，1 存在未识别文件或错误，2 缺少参数或未找到 PDF，3 启动失败。"
                    ),
                    new HelpDetailSection(
                        "开源引擎与第三方许可",
                        "PDF 矢量与渲染引擎：PDFium（许可文件位于「许可证」目录）。",
                        "条码编码引擎：ZXing.Net 0.16.11（Michael Jahn 及贡献者，Apache License 2.0，见 LICENSE-ZXing.txt）。",
                        "差异区文字识别：ONNX Runtime CPU + PP-OCRv4 本地模型，完全离线运行。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicExtractorOverview, TopicSettingsGuide }
            });

            // ==================== 2. 首页与 AI ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicHomeAi,
                CategoryId = "home",
                CategoryTitle = "AI 首页与对话",
                Title = "AI 助手、流式步骤、历史对话留存与宽屏展开",
                Summary = "全功能通用对话与包装工程问答、实时流式输出与逐步骤进度、本地持久化历史对话留存、自由加宽/拖拽 AI 面板、实时界面视觉感知与全软件代操作。",
                Order = 10,
                Keywords = new List<string> { "首页", "ai", "窄窗", "加宽", "宽屏", "拖拽", "分隔条", "流式", "实时步骤", "历史对话", "留存", "指令", "胶囊", "预填", "缺项", "拖入", "核对", "离线", "意图", "界面感知", "视觉", "截图", "markdown", "思考", "新建对话" },
                Steps = new List<string>
                {
                    "在右侧 AI 伴随窗底部胶囊输入框中可自由进行通用问答、包装/刀模工程咨询或直接下达软件操作指令，也可点击回形针或拖入 PDF / AI / 图片 / 刀线 .json 文件。",
                    "需要更舒适的阅读宽度时，可在纯 AI 窗拖拽窗口左边缘（最宽 760 DIP）或点击顶栏「加宽/窄窗」按钮一键切换 380/580；在工作区并排模式下可拖动左右面板间的细分隔条（300–640 DIP，双击恢复默认）或点击一键加宽。",
                    "所有对话自动本地持久化保存（重启软件不丢失），点击「+」新建对话会自动归档当前会话，点击顶部「历史对话」可随时搜索、切回或删除过往对话；在线模式下自动开启 SSE 流式输出、实时思考与逐步骤状态反馈（最高支持 16 轮连续工具协作）。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("完整指令", "生成 100 个流水码", "展开并预填", "数量 = 100（带星标与来源）", true),
                    HelpExampleCard.CreateFlow("缺少关键项", "生成一批流水码", "高亮引导", "数量留空 · 聚焦缺项 · 禁导出", false),
                    HelpExampleCard.CreateFlow("包装对比", "拖入两份 PDF 稿件", "窄窗先核对", "旧版 / 新版可交换 · 点「开始校验」才展开", true)
                },
                Note = "1.0 合并为唯一 AI 入口（通过右栏星光图标或 Ctrl+1 访问）；未配置 API Key 时零配置离线意图路由开箱即用，且在线前默认使用文件别名保护隐私。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "离线意图路由、在线流式多步引擎与界面视觉感知",
                        "离线模式：无需网络与 API Key，可直接解析文版提取、流水码、包装校验、包装刀线（含厂用飞机盒、水口/反压线、锁底方向与折边/盖耳/斜距/插脚改参）、主题切换与界面检查指令并调度原生工具。",
                        "在线模式：在「设置 → AI 连接」配置 OpenAI 兼容接口后支持 SSE 流式输出（实时展示思考内容与每一步工具执行状态）、最高 16 轮连续工具自检协同与多轮上下文对话；视觉模型可直接查看界面截图，纯文本模型自动降级无报错。",
                        "历史留存与面板加宽：对话自动保存至本地配置目录并在重启后保留，点击「新建对话」不会清空历史；纯 AI 模式与工作区并排模式均支持自由拖拽或一键加宽，宽度偏好自动记忆。"
                    ),
                    new HelpDetailSection(
                        "示例指令、最近任务与运行中提示",
                        "窄窗顶部「示例指令」与「最近任务」互斥展开；点击最近任务优先聚焦已打开标签，已关闭则按快照重建并检查文件可用性。",
                        "从工具切回 AI 窄窗时，工具页签与工作状态完整保留；有后台运行任务时，右侧图标列对应工具会显示圆点提示。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicAiConfig, TopicSerialNextBatch }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicAiConfig,
                CategoryId = "home",
                CategoryTitle = "AI 首页与对话",
                Title = "配置在线大模型",
                Summary = "接入 DeepSeek / Qwen / OpenAI / Gemini / Ollama / LM Studio 与 DPAPI 加密说明。",
                Order = 20,
                Keywords = new List<string> { "api", "key", "deepseek", "qwen", "openai", "gemini", "ollama", "lm studio", "dpapi", "测试连接" },
                Steps = new List<string>
                {
                    "点击右下角齿轮「设置」或按 Ctrl+,，切换到「AI → AI 连接」。",
                    "选择服务商预设（自动填充 Base URL 与推荐模型），填写 API Key（本地 Ollama / LM Studio 可留空）。",
                    "点击「测试连接」验证连通与延迟，确认无误后在底部操作栏点击「保存」。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "支持的服务商预设",
                        new HelpKeyValueItem("云端服务", "DeepSeek · Qwen · OpenAI · Gemini · 自定义 OpenAI 兼容接口"),
                        new HelpKeyValueItem("本机部署", "Ollama (localhost:11434/v1) · LM Studio (localhost:1234/v1)"),
                        new HelpKeyValueItem("密钥安全", "API Key 经 Windows DPAPI 当前用户本机加密保存，不以明文落盘")
                    )
                },
                Note = "AI 连接参数属于重要配置：修改后需手动点击「保存」，校验失败时将提示错误且不会覆盖原有效配置。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "执行策略与超时设置",
                        "写入前确认：写盘前强制展示确认卡片，适合生产环境防呆。",
                        "全自动执行：AI 直接连续调用只读与写入工具，适合熟悉流程的高频批处理。",
                        "请求超时支持在「AI → 执行策略」按网络与模型速度自定义（建议 30–120 秒）。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicHomeAi, TopicSettingsGuide }
            });

            // ==================== 3. 文版提取 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicExtractorOverview,
                CategoryId = "art",
                CategoryTitle = "文版提取",
                Title = "文版提取快速上手",
                Summary = "导入 PDF 文版队列、预览原页/键位图/Logo、配置倍率与配色并批量导出。",
                Order = 10,
                Keywords = new List<string> { "文版", "提取", "键位图", "pdf", "倍率", "20x", "配色", "png", "svg", "队列" },
                Steps = new List<string>
                {
                    "拖入 PDF 或文件夹到队列，或点击左侧「添加 PDF」多选文件（选中文件按 Delete 移除）。",
                    "在画布顶部切换「原页 / 键位图 / Logo」核对提取效果；滚轮缩放、拖拽平移、双击复位。",
                    "在右侧调整导出倍率（默认 20×）与配色，确认底部输出目录后点击主按钮批量导出。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "导出产物对照（每个键盘页）",
                        new HelpKeyValueItem("原图 PNG", "*@20x.png · 按镭雕内容紧裁，贴图专用"),
                        new HelpKeyValueItem("矢量 SVG", "*.svg · 矢量键位轮廓，保留精确比例"),
                        new HelpKeyValueItem("对比预览图", "*_preview.png · 带底色便于肉眼核对字形")
                    )
                },
                Note = "右侧「设为默认」仅写入新建任务默认值，不会影响已打开的其他文版提取标签；内存紧张时可将倍率降为 10× 或 5×。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "批量设置与单文件配色",
                        "即时预览项（开关）：平滑描边（拟合分段折线减轻阶梯）、单独导出 Logo（移出主图并保持键位画布尺寸不变）。",
                        "执行组合项（复选框）：按文件建目录（为每份 PDF 建子目录）、导出 Logo 坐标（另存位置说明 TXT）。",
                        "单文件配色：右下「当前文件配色」可单独覆盖当前 PDF 的键位图和 Logo 配色；选「跟随批量」则沿用默认键位配色。",
                        "通用文版默认透明底黑字，CX29 专用模板默认黑底白字；透明底在画布上以棋盘格显示，预览反色按钮仅改显示不改成品。"
                    ),
                    new HelpDetailSection(
                        "多页识别与输出目录规则",
                        "配色示意图、参数表、空白页和鼠标页通常自动跳过；存在多有效配列（如正视图 P1 与治具图 P3）时会分别导出。",
                        "20× 表示每 PDF 点约 20 像素，大图在部分看图软件可能打不开，请先以预览图核对后再用原图或 SVG。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicExtractorEdit, TopicExtractorLogo }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicExtractorEdit,
                CategoryId = "art",
                CategoryTitle = "文版提取",
                Title = "键位图编辑与手动校正",
                Summary = "原页框选键区/Logo 与键位图框选、套索、点选删除及撤销隔离规则。",
                Order = 20,
                Keywords = new List<string> { "框选", "套索", "点选", "删除", "撤销", "恢复自动", "手动校正", "编辑", "esc", "ctrl+z" },
                Steps = new List<string>
                {
                    "若自动识别漏提或混入标注，先切到「原页」，用左侧竖栏「框选键位 (K)」或「框选 Logo (L)」重新圈定范围。",
                    "切到「键位图」，使用左侧竖栏「框选删除 / 套索删除 / 点选删除」清理多余笔画（按 Esc 退出工具）。",
                    "误删时点「撤销」或按 Ctrl+Z 逐步恢复；需全部重来时在原页点击「恢复自动」。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "画布左侧竖栏按视图自动过滤",
                        new HelpKeyValueItem("原页视图", "平移 (H) · 框选键位 (K) · 框选 Logo (L) · 撤销 · 恢复自动"),
                        new HelpKeyValueItem("键位图视图", "平移 (H) · 框选删除 · 套索删除 · 点选删除 · 撤销 · 重置"),
                        new HelpKeyValueItem("Logo 视图", "平移 (H) · 视图缩放与反色核对")
                    )
                },
                Note = "建议先在原页完成框选，再进入键位图删除多余笔画；重新框选会重置本页的删除历史。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "三种删除方式细节",
                        "点选删除：鼠标悬停笔画呈红色高亮后单击即可连续删除，细小图案可先滚轮放大。",
                        "框选与套索删除：均按轮廓外接框中心是否落入范围判断，中心在内即删除整条轮廓。",
                        "如果原稿将多笔合并为一条路径，点击会整体删除；已分离的 Logo 不参与键位图删除。"
                    ),
                    new HelpDetailSection(
                        "手动框选注意事项与隔离边界",
                        "框选键位需包住完整正面键区并避开尺寸标注、侧视图和参数表；框选仅限制筛选范围，不能对无矢量字符的扫描图补出文字。",
                        "编辑与选区按「当前任务 → 当前文件 → 当前页」完全隔离：切文件、翻页或切换标签不会串台，移出队列或关闭标签后不写回原 PDF。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicExtractorLogo, TopicExtractorOverview }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicExtractorLogo,
                CategoryId = "art",
                CategoryTitle = "文版提取",
                Title = "Logo 分离与适用范围",
                Summary = "品牌标志自动分离规则、单独导出产物以及矢量文版适用边界。",
                Order = 30,
                Keywords = new List<string> { "logo", "标志", "标样", "cx29", "cx26", "坐标", "扫描", "加密", "适用范围" },
                Steps = new List<string>
                {
                    "保持「单独导出 Logo」开启，程序会自动对照文版标志标样与空格键独立图案分离品牌标志。",
                    "切到「Logo」视图确认标志完整，需要位置说明时勾选「导出 Logo 坐标」。",
                    "若标志与功能键重叠、为位图或存在多枚标志，切回原页手动「框选 Logo」或关闭分离保留在键位图。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "已验证典型文版与边界",
                        new HelpKeyValueItem("通用矢量识别", "英/法/俄转曲字符与描边图标（CK111 / CK120G / CK300U / CX26 等）"),
                        new HelpKeyValueItem("专用模板", "CX29A / CX29B 美键及 CX29PRO 太空人 US 矢量文版"),
                        new HelpKeyValueItem("不支持类型", "纯扫描图片 PDF 与加密 PDF 无法直接提取矢量轮廓")
                    )
                },
                Note = "导出的产品贴图与矢量轮廓用于贴图和镭雕参考，生产下单前请核对实际尺寸、键数与镭雕位置。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "Logo 独立产物与侧视图标样",
                        "_Logo 文件包含紧裁 PNG、SVG 与带底色预览图；默认透明底跟随主图字色，也可在当前文件配色中单独指定底色。",
                        "正面键区无标志但侧视图与正向标样匹配时，将单独导出标样，并在坐标 TXT 中注明无主键区坐标。",
                        "CX29 专用模板沿用原始键位处理，不执行通用标志定位。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicExtractorOverview, TopicExtractorEdit }
            });

            // ==================== 4. 流水码 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicSerialNextBatch,
                CategoryId = "sn",
                CategoryTitle = "流水码",
                Title = "续接下一批",
                Summary = "快速顺延起始流水号生成下一批条码，保持生成数量不变。",
                PluginKey = "sn",
                Order = 10,
                Keywords = new List<string> { "续接", "下一批", "顺延", "起始号", "末号", "流水码", "条码", "批次" },
                Steps = new List<string>
                {
                    "核对当前批次的末号。",
                    "点击“续接下一批”。",
                    "检查新首号与数量，再导出。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("当前批次", "00001 - 00100", "下一批", "00101 - 00200", true)
                },
                Note = "数量不变。导出前请核对已有号段。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "续接规则与防重号提示",
                        "点击「续接下一批」后，新的起始流水号严格等于「上批末号 + 1」，生成数量与编码前缀/后缀保持不变。",
                        "若顺延后的末号超过当前流水位数上限，界面会立即提示，请先增加流水位数或调小数量。",
                        "重开任务会加载默认参数，程序不自动跨会话记忆历史号段；正式生产导出前请务必对照已有「分箱范围.csv」核对起止编号。"
                    ),
                    new HelpDetailSection(
                        "切页保留状态",
                        "在右侧参数区切换「编码 / 排版 / 导出」三个页签时，已输入的号段、首末号与实时整版预览都会完整保留。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSerialPerBox, TopicSerialEncoding, TopicSerialDiecut }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicSerialPerBox,
                CategoryId = "sn",
                CategoryTitle = "流水码",
                Title = "修改每箱数量",
                Summary = "按装箱规格设置每箱数量与每行列数，理解箱数与页数的关系。",
                PluginKey = "sn",
                Order = 20,
                Keywords = new List<string> { "每箱", "分箱", "列数", "分页", "页数", "箱数", "末页", "尾箱" },
                Steps = new List<string>
                {
                    "在右侧参数区切换到「编码」或「排版」，输入「每箱数量」（1–500）与「每行最多列数」（1–32）。",
                    "观察预览底部统计条确认总箱数、总页数及当前页个数，可输入页码或点跳末页核对尾箱。",
                    "若该规格为常用订单标准，可点击「设为默认」供之后新建的流水码任务复用。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("总数 121 · 每箱 50", "第 1 箱 00001–00050 / 第 2 箱 00051–00100", "第 3 箱（末页）", "21 个（余位留空）", true),
                    HelpExampleCard.CreateSpec(
                        "画布容量与参数范围",
                        new HelpKeyValueItem("每箱可排一页", "箱数与页数相等（如 3 箱 · 3 页）"),
                        new HelpKeyValueItem("画布放不下整箱", "自动按箱拆页，状态栏分别显示「箱数」与「页数」（如 3 箱 · 6 页）"),
                        new HelpKeyValueItem("合法取值范围", "数量 1–100000 · 每箱 1–500 · 列数 1–32 · 流水位数 1–14")
                    )
                },
                Note = "每页均按从左到右、逐行向下排列，尾箱不足整箱时剩余格位留空且保持统一刀线尺寸。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "按箱核对、滚轮缩放与快速跳转",
                        "预览画布支持鼠标滚轮直接以光标为中心无级缩放（25%–800%，无需按 Ctrl），放大后按住左键或中键拖拽平移，双击画布或点击底部「自适应」一键复原。",
                        "使用底部页码框输入页号后回车，或点击「上一页 / 下一页 / 末页」即可预览任意箱次排布；切换「整版 / 单码」视图可放大核对单个条码的编号文字、字高与静区宽度。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSerialNextBatch, TopicSerialDiecut }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicSerialEncoding,
                CategoryId = "sn",
                CategoryTitle = "流水码",
                Title = "按订单设置编码与条码标准",
                Summary = "配置型号、年月、流水位数与颜色后缀，了解 Code 128 与数字类码制约束。",
                PluginKey = "sn",
                Order = 30,
                Keywords = new List<string> { "编码", "code128", "code39", "code93", "itf", "ean13", "ean8", "upca", "纯数字", "年月", "本月" },
                Steps = new List<string>
                {
                    "选择条码标准（默认 Code 128），按订单填写型号、6 位年月（或点「本月」）、起始号、位数和颜色代码。",
                    "核对画布上方的「首号」与「末号」实时预览；型号、年月与颜色均可按需留空。",
                    "使用 EAN-13 / EAN-8 / UPC-A / ITF 等数字类码制时，可先点「纯数字示例」快速重置合法位数。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "默认订单组合示例：MU62720260600001G",
                        new HelpKeyValueItem("Code 128（默认）", "支持半角英文、数字及可打印 ASCII 符号"),
                        new HelpKeyValueItem("Code 39 / 93", "仅支持大写英文、数字、空格及 - . $ / + %"),
                        new HelpKeyValueItem("ITF / EAN / UPC", "纯数字：ITF 需偶数位；EAN-13/EAN-8/UPC-A 分别填 12/7/11 位（自动追加校验码）")
                    )
                },
                Note = "颜色代码仅作为编号文字后缀，输出条码与编号统一为纯黑色；零售商品码请使用正式分配号段。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "AI 预填与缺项保护",
                        "通过首页 AI 进入流水码时，若指令缺少生成数量，输入框会高亮提示并自动聚焦，补齐有效数值前导出按钮保持禁用。",
                        "单码总长度最长 80 位，末号位数超出「流水位数」时会立即报错拦截。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSerialNextBatch, TopicSerialDiecut }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicSerialDiecut,
                CategoryId = "sn",
                CategoryTitle = "流水码",
                Title = "整版刀线、画布与输出清单",
                Summary = "整版一圈 / 每码一圈 / 无刀线模式说明、画布外扩以及导出的 PDF/SVG/CSV 文件清单。",
                PluginKey = "sn",
                Order = 40,
                Keywords = new List<string> { "刀线", "cutcontour", "画布外扩", "最小内距", "整版一圈", "每码一圈", "pdf", "svg", "csv", "清单" },
                Steps = new List<string>
                {
                    "在「排版」中选择刀线模式：「整版一圈」「每码一圈」或「无刀线」。",
                    "按刀模成品尺寸设置刀线总宽/总高、最小内距与画布外扩（建议外扩不少于线宽的一半）。",
                    "导出后点击「打开目录」，核对印刷 PDF、CutContour 刀线文件与分箱范围 CSV。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("刀线 210 × 100 mm", "每边画布外扩 5 mm", "导出画布尺寸", "220 × 110 mm（居中留白）", true),
                    HelpExampleCard.CreateSpec(
                        "批次输出文件清单",
                        new HelpKeyValueItem("整批条码.pdf", "矢量印刷稿（编号已转曲），100% 实际尺寸打印"),
                        new HelpKeyValueItem("刀线.pdf / 条码与刀线.pdf", "含 CutContour 专色轮廓，与印刷稿页码及纸张严格一致"),
                        new HelpKeyValueItem("每箱 SVG & 刀线 SVG", "可选输出，每页一份，每个码单独分组"),
                        new HelpKeyValueItem("清单与规格", "分箱范围.csv · 流水明细.csv · 原始编号.txt · 规格.txt")
                    )
                },
                Note = "「整版一圈」下即使最后一页只排一个码也保持统一刀框；「每码一圈」零间距共边只切一次；「生成中」开头目录表示未完成不可生产。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "打样与表格导入注意",
                        "切割前请核对设备的 CutContour 专色识别，并先以实际设备试印、扫码和试切。",
                        "CSV 清单中纯数字或公式开头字段前带保护单引号防 Excel 误转科学计数法；系统精确导入请直接读取「原始编号.txt」。",
                        "单码宽度含左右静区，高度含编号文字；文字过长时会自动微缩避免溢出。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSerialNextBatch, TopicSerialPerBox }
            });

            // ==================== 5. 包装校验 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicProofOverview,
                CategoryId = "proof",
                CategoryTitle = "包装校验",
                Title = "包装校验快速上手",
                Summary = "选择新旧 PDF / 兼容 AI 稿件，点击红框或列表自动切换并排放大对照。",
                PluginKey = "proof",
                Order = 10,
                Keywords = new List<string> { "包装", "校验", "差异", "并排", "旧版", "新版", "红框", "局部", "交换版本", "ai" },
                Steps = new List<string>
                {
                    "分别选择或同时拖入旧版（基准稿）与新版（待校稿）PDF / 兼容 AI 文件，顺序不对点「交换版本」。",
                    "点击「开始校验」，完成后在「差异」视图点击任意红框，或单击右侧差异列表项。",
                    "界面自动切到左旧右新「并排」并同步放大该处；用 ‹ › 或左右方向键逐处核对，按 Esc 或点「整页」返回。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("点击红框或列表项", "差异整页视图", "自动同步局部放大", "左旧版  |  右新版", true),
                    HelpExampleCard.CreateSpec(
                        "四种画布视图模式",
                        new HelpKeyValueItem("差异", "红色高亮标出画面变化区域，橙框标出疑似 REV 版次"),
                        new HelpKeyValueItem("并排", "左旧右新同步缩放与平移，支持逐处切换联动"),
                        new HelpKeyValueItem("旧版 / 新版", "单独查看基准稿或待校稿原渲染画面")
                    )
                },
                Note = "返回「整页」后仍保留当前选中的差异高亮定位；在「校验设置」修改条件后会出现「重新校验」提示条。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "Illustrator AI 文件兼容说明",
                        "支持 PDF 与含 PDF 兼容内容的 AI 混合比对（如旧版 PDF 与新版 AI）。",
                        "程序读取保存时写入的 PDF 画面，无法读取 AI 私有未保存图层或外部未更新链接；若仅显示提示页，请在 Illustrator 另存时勾选「创建 PDF 兼容文件」。"
                    ),
                    new HelpDetailSection(
                        "示例数据快速试用",
                        "程序同级目录自带「包装校验示例」（旧版.pdf / 新版.pdf），含型号变更、图块改色与转曲文字改动 3 处典型差异，可随时验证流程。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicProofModes, TopicProofReport }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicProofModes,
                CategoryId = "proof",
                CategoryTitle = "包装校验",
                Title = "校验模式、自动对齐与 OCR",
                Summary = "选择标准/精细/原始像素三档灵敏度，掌握自动对齐画面与 PP-OCRv4 使用时机。",
                PluginKey = "proof",
                Order = 20,
                Keywords = new List<string> { "标准校验", "精细校验", "原始像素", "自动对齐", "刀线套准", "ocr", "rev", "版次", "色差" },
                Steps = new List<string>
                {
                    "日常审稿优先选「标准校验」并开启「自动对齐画面」，可过滤转曲抗锯齿碎框并抵消整体平移/等比缩放。",
                    "复查连续微弱色差改用「精细校验」；核对印刷尺寸、刀线套准或出血时务必关闭「自动对齐画面」。",
                    "开启「识别差异区文字」后，本地 PP-OCRv4 会辅助读取转曲/图片文字改动，并将 REV+日期标为橙框。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "三档校验灵敏度对比",
                        new HelpKeyValueItem("标准校验（推荐）", "RGB 通道差 12 起筛，结合邻域连贯性抑制抗锯齿碎框"),
                        new HelpKeyValueItem("精细校验", "RGB 通道差 1 起筛，结合噪声过滤，适合细微色差复查"),
                        new HelpKeyValueItem("原始像素", "通道差 1 全量保留，强制原位不对齐，用于底层细节排查")
                    )
                },
                Note = "修改灵敏度、自动对齐或 OCR 选项后，原有校验结果不会静默失效，而是显示醒目提示条提醒一键重新校验。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "自动对齐边界条件",
                        "程序按页码配对估算整体平移与等比缩放，仅在显著改善匹配度时采用，并在详情单列位移、缩放及原始画板尺寸。",
                        "不做自动重排页码、旋转、非等比拉伸或逐块归位；大面积裁切、极少对象或主体重画时请人工复核整页。"
                    ),
                    new HelpDetailSection(
                        "PP-OCRv4 本地识别范围",
                        "每页识别前 24 个差异区域、每区每版最多 12 行；低置信度或双版一致时不给确定结论。",
                        "小字、竖排、倒置、艺术字与复杂底图仍需人工核对；关闭 OCR 仍完整执行画面、文字层与矢量路径校验。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicProofReport, TopicProofOverview }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicProofReport,
                CategoryId = "proof",
                CategoryTitle = "包装校验",
                Title = "解读结果与 HTML 报告",
                Summary = "理解红框/橙框、文字层与矢量路径差异，以及 HTML 报告存档与保密注意事项。",
                PluginKey = "proof",
                Order = 30,
                Keywords = new List<string> { "报告", "html", "png", "文字层", "矢量路径", "300dpi", "保密", "坐标" },
                Steps = new List<string>
                {
                    "校验完成后点击底栏「查看报告」在浏览器打开 HTML 报告，点击局部图可放大原尺寸。",
                    "除画面红/橙框外，同时核对下方单独列出的文字层整行差异与矢量路径结构变动。",
                    "转交或归档报告时，请连同该批次目录下的全部 PNG 图片一起打包。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "渲染精度与报告容量",
                        new HelpKeyValueItem("渲染规格", "白底 RGB，目标 300 dpi（长边 ≤ 6000 px，约 1600 万像素内）"),
                        new HelpKeyValueItem("标注上限", "图上标号最多 150 处；HTML 展示每页前 12 处局部对照与前 150 处坐标"),
                        new HelpKeyValueItem("检查边界", "不替代专色版、分色、印刷叠印、批注、条码可读性与合规性审查")
                    )
                },
                Note = "报告目录包含完整设计稿渲染画面，请严格按客户原稿保密等级保存与传阅。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "文字层与路径差异说明",
                        "双版均有文字层时单独列出整行文本增删改；仅单边有文字层时按画面比对并提示已转曲或图片化。",
                        "矢量路径按坐标、绘制模式、线宽与颜色比对，重新分组、转曲或平移可能改变路径数，不计入红框总数但须一并确认。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicProofOverview, TopicProofModes }
            });

            // ==================== 5.5 包装刀线 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicDielineOverview,
                CategoryId = "dieline",
                CategoryTitle = "包装刀线",
                Title = "包装刀线生成、工程变量、部位标注高亮与 148 盒型库",
                Summary = "内置 148 种包装盒型（含厂用双壁飞机盒 N15–N22 与真互锁 1-2-3 别底 HX7）、SLQMF 级细粒度工程变量、绿色结构部位标注、改哪亮哪实时高亮与 DXF/SVG/PDF 导出。",
                PluginKey = "dieline",
                Order = 10,
                Keywords = new List<string> { "包装刀线", "刀线", "刀模", "盒型", "盒型库", "飞机盒", "厂用飞机盒", "双壁飞机盒", "天地盒", "双插盒", "扣底盒", "别底", "锁底", "部位标注", "高亮", "折边", "凸A", "凸B", "侧耳", "盖耳", "斜距", "插脚宽", "插脚高", "锁口", "开窗", "开放画板", "水口", "避位槽", "清角槽", "锁槽", "反压线", "dxf", "svg", "pdf", "cutcontour", "crease", "perf", "glueguide", "reversecrease", "工单", "核尺寸", "打样" },
                Steps = new List<string>
                {
                    "点击右侧图标列「包装刀线」或按 Ctrl+5 打开工具；点击「切换盒型 / 盒型库」可按分类、收藏、最近使用、自定义模板或中文名/编号（如 N15、HX7、HX24、HX39）浏览全部 148 种盒型。",
                    "在右侧【参数】与【工艺】页调整长宽高、纸厚预设与对应盒型的细粒度结构变量（飞机盒支持开槽/背脊/折边/凸A/凸B/侧耳/盖耳/斜距；扣底/彩盒支持盖位、底大片位置、双插底、锁口、插脚宽/高与糊口插口）；悬停、聚焦或修改任意参数时，画布对应结构部位实时橙色高亮并浮标示值。",
                    "左侧锐角白纸画布实时刷新展开图并同步标注总尺寸（规范两位小数）与绿色结构部位名（可在底栏「标注 / 部位」独立开关），同时输出刀长、压痕长与生产工艺自检提醒；在【导出】页一键输出 SVG / DXF / 专色 PDF 及核尺寸图/加工工单。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "分层颜色与导出图层规范（1:1 毫米单位）",
                        new HelpKeyValueItem("CutContour（红实线）", "切割外轮廓、避位水口、实体锁槽与模切开窗，PDF 专色分色输出"),
                        new HelpKeyValueItem("Crease（蓝虚线）", "正向压痕折线，与切割层严格分离便于刀模/割样机识别"),
                        new HelpKeyValueItem("Perf（橙虚线）", "易撕线/点断线（如 N01/N22 易撕电商飞机盒）"),
                        new HelpKeyValueItem("GlueGuide（绿定位线）", "贴胶定位参考线，仅作定位标识不参与切割"),
                        new HelpKeyValueItem("ReverseCrease（紫虚线·可选）", "反压线图层，适用于双壁折边与回折结构的反向压痕标记")
                    ),
                    HelpExampleCard.CreateFlow("厂用飞机盒 + 工艺调整", "做一个300×200×60的厂用双壁飞机盒，水口3毫米", "自动选型 N15 并开水口", "N15 厂用双壁前扣飞机盒 · 水口 3 mm · 实体锁槽", true),
                    HelpExampleCard.CreateFlow("AI 视觉检查 + 改参导出", "看看当前刀线有什么问题 → 长度改为250并导出DXF", "读取画布并确认写盘", "检查水口/槽宽提醒 · 更新参数 · 弹确认卡片", true)
                },
                Note = "参考结构仅供打样验证，大货生产前请实物折样核对。内外尺寸按单层纸厚估算，正式量产前请结合实际纸材、瓦楞回弹与刀模工艺试切折样。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "生产级水口、实体锁槽与反压线工艺说明",
                        "水口 / 避位清角槽（默认开启）：在折耳、侧翼、糊口与盖板交汇处切出避位退让缺口（填 0 按纸厚自动计算，瓦楞 ≥ 2 mm，卡纸 ≥ 0.8 mm），消除折盒卡纸与顶角起鼓，大幅提升作业人员折盒效率。",
                        "实体锁槽宽度：以带圆角/倒角的闭合矩形/长圆孔替代零宽单切缝（填 0 按纸厚自动计算 ≥ 1.8 mm），配合折边内缩斜边引导，插扣顺滑不易撕裂瓦楞纸。",
                        "反压线（可选）：开启后为双壁回折与反向折痕输出独立紫色虚线图层 ReverseCrease（SVG/DXF/PDF 专色同步分层）。"
                    ),
                    new HelpDetailSection(
                        "148 种盒型与厂用飞机盒系列（N15–N22）",
                        "新增 8 款工厂高频实产飞机盒：N15 厂用双壁前扣飞机盒、N16 三面双壁重型飞机盒、N17 双插耳前锁飞机盒、N18 无胶自锁电商飞机盒、N19 中空护边防撞飞机盒、N20 手提重型飞机盒、N21 外插耳防盗锁飞机盒、N22 易撕双胶条电商飞机盒。",
                        "盒型库支持 7 大分类、中文名/别名/编号即时检索、星标收藏、最近使用、自定义参数模板管理，以及「切换盒型时保留当前长宽高」开关。"
                    ),
                    new HelpDetailSection(
                        "尺寸基准、开放画板、导出产物与 AI 协同",
                        "支持压线中心 / 内尺寸（+1×纸厚）/ 外尺寸（−1×纸厚）三种基准；开放画板（N09）与任意盒型均支持以 外/刀/折/撕 指令编写自定义轮廓，并支持 .json 参数文件保存与拖入恢复。",
                        "导出产物含 1:1 毫米级 SVG、AutoCAD DXF、专色分色 PDF、核尺寸图（_核尺寸.svg）、含水口/槽宽/反压线说明的加工工单（_工单.txt）与参数备份（.json）。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicHomeAi, TopicSettingsGuide, TopicShortcuts }
            });

            // ==================== 6. 窗口与标签页 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicTabsSplit,
                CategoryId = "workspace",
                CategoryTitle = "窗口与标签页",
                Title = "窄窗收展与多任务标签页",
                Summary = "右侧 AI 伴随窗与左侧工具抽屉平滑切换、顶栏轻量胶囊标签、同工具多开隔离与 F1 帮助定位。",
                Order = 10,
                Keywords = new List<string> { "标签", "窄窗", "展开", "收起", "多开", "拖拽", "排序", "中键", "抽屉" },
                Steps = new List<string>
                {
                    "单击右侧图标列工具回到该工具最近活跃任务并展开左侧工具区；点击顶栏「+」或中键点击右栏图标新开独立任务标签。",
                    "左键点击顶栏标签快速切换任务，左键拖拽标签可自由调整顺序，中键或右键可关闭标签；工作区与右侧 AI 栏之间的细分隔条可自由拖动调宽（300–640 DIP，双击恢复默认），纯 AI 窄窗也可拖拽左边缘扩至最宽 760 DIP 或点顶栏按钮一键加宽。",
                    "点击收起抽屉、按 Ctrl+1 或关闭最后一个工具标签即收窄回 AI 视图，已有任务标签与滚动位置均自动保留。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "多开隔离与标签操作",
                        new HelpKeyValueItem("独立任务会话", "每个标签独立保存队列、参数、预览、撤销栈、输出目录与进度"),
                        new HelpKeyValueItem("标签快捷操作", "左键切换 · 中键关闭 · 拖拽排序 · 右键关闭当前或其他标签"),
                        new HelpKeyValueItem("F1 帮助定位", "窄窗内暂显帮助不扩窗；工作区打开/复用内置帮助标签，关闭后自动回到原任务")
                    )
                },
                Note = "按 Ctrl+B 在窄窗内仅暂显工具名与搜索浮层而不扩宽窗口；在宽屏工作区可切换右侧 48 / 196 宽度。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "典型并发场景示例",
                        "第一个文版提取标签正在导出 20× 高清批次，同时新开第二个文版提取标签将倍率改为 5× 或切换到包装校验，切回时各标签状态独立保存，互不干扰。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSettingsGuide, TopicShortcuts }
            });

            // ==================== 7. 设置与插件 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicSettingsGuide,
                CategoryId = "settings",
                CategoryTitle = "设置与插件",
                Title = "独立设置窗口与默认值规则",
                Summary = "即时生效选项 vs 校验后保存配置、插件默认值「仅用于新建任务」隔离规则。",
                PluginKey = "settings",
                Order = 10,
                Keywords = new List<string> { "设置", "主题", "浅色", "深色", "默认值", "设为默认", "恢复默认", "保存", "校验", "迁移" },
                Steps = new List<string>
                {
                    "点击右下角齿轮「设置」或按 Ctrl+, 打开独立设置窗口（支持自由移动、调整大小与左侧常驻搜索）。",
                    "外观主题（深色/浅色/跟随系统）与「减少动效」等普通开关即时生效；输出路径、AI 连接、执行策略与插件默认值修改后底部出现操作栏，点击「保存」先校验再生效。",
                    "在「扩展 → 插件设置」中修改的各模块默认值右上标注「仅用于新建任务」，不会改动已打开任务的参数。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateFlow("默认 20× → A 改 10×", "新建 B 仍为 20×", "在 A 点「设为默认」", "新建 C 为 10×，B 保持 20×", true)
                },
                Note = "当某项数值、路径或 URL 配置无效时，保存会被拦截并定位到出错字段，绝不会覆盖原有有效配置。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "配置存储与版本备份迁移",
                        "提效工具箱 " + ToolboxIdentity.EditionLabel + " 配置独立存储在 %LocalAppData%\\WangStudio\\Toolbox10\\settings.json（1.x 版本平滑共享升级不丢配置），与历史版本完全隔离。",
                        "首次检测到旧版配置（优先 7.0，其次 6.0 Flash / 5.0 / 4.8）时，会先原样备份（如 settings.7.0.backup.json），再校验并原子迁移主题、路径、偏好与加密 API Key。"
                    ),
                    new HelpDetailSection(
                        "文件输出与防覆盖策略",
                        "在「通用 → 文件与输出」可统一配置默认输出根目录以及目录/文件冲突策略（默认创建独立时间戳批次目录防误覆盖）。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicPluginsGuide, TopicAiConfig }
            });

            AddBuiltIn(new HelpTopic
            {
                Id = TopicPluginsGuide,
                CategoryId = "settings",
                CategoryTitle = "设置与插件",
                Title = "外部插件热插拔与开发规范",
                Summary = "安装第三方插件 DLL、异常自动隔离与统一视觉规范检查。",
                Order = 20,
                Keywords = new List<string> { "插件", "扩展", "dll", "热插拔", "规范", "sample", "检查脚本" },
                Steps = new List<string>
                {
                    "将兼容的外部插件 DLL 放入程序同级 Plugins\\ 目录后重启即可自动发现加载（外部插件自动出现在右侧导航栏中段，达到 8 个时自动启用过滤框）。",
                    "插件加载异常或快捷键冲突会自动隔离并提示，不阻塞主程序启动，可在「设置 → 插件设置」查看全部加载状态。",
                    "开发插件时请遵循 Plugins\\插件开发约束.md，并使用 tests\\检查插件规范.ps1 执行静态合规扫描。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateSpec(
                        "插件接入核心约束",
                        new HelpKeyValueItem("多开隔离", "通过 CreateTaskView(ToolTaskContext) 为每个标签创建独立状态实例"),
                        new HelpKeyValueItem("视觉一致", "使用宿主 DynamicResource 语义色、柔和圆角令牌与统一样式，禁止硬编码色值"),
                        new HelpKeyValueItem("图标与快捷键", "未设图标自动回退至 IconGeoExt；禁止私有 Window / MessageBox 与抢占宿主保留快捷键")
                    )
                },
                Note = "源码 Plugins\\SamplePlugin\\SampleToolPlugin.cs 提供了演示多开隔离、默认值与帮助注册的最小可编译范例。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "静态扫描检查项（tests\\检查插件规范.ps1）",
                        "检测局部重写主题画刷、私有控件模板、违规硬编码圆角、硬编码色值、重复或冲突快捷键以及未经声明的窗口入口。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicSettingsGuide, TopicTabsSplit }
            });

            // ==================== 8. 快捷键速查 ====================
            AddBuiltIn(new HelpTopic
            {
                Id = TopicShortcuts,
                CategoryId = "shortcuts",
                CategoryTitle = "快捷键",
                Title = "快捷键速查",
                Summary = "全局壳层、标签页、文版编辑与包装校验常用键盘快捷键总览。",
                Order = 10,
                Keywords = new List<string> { "快捷键", "热键", "f1", "ctrl+k", "ctrl+b", "ctrl+z", "esc", "方向键", "中键" },
                Steps = new List<string>
                {
                    "在任意工作区直接按快捷键即可触发，图标按钮悬停提示均同步标注对应按键。",
                    "工具内部编辑模式（框选、套索、点选删除、局部放大）均支持按 Esc 一键退出或还原。"
                },
                Examples = new List<HelpExampleCard>
                {
                    HelpExampleCard.CreateShortcuts(
                        "全局与导航",
                        new HelpKeyValueItem("F1", "窄窗内暂显帮助；工作区打开/复用内置帮助标签并定位当前工具主题"),
                        new HelpKeyValueItem("Ctrl + K", "打开命令、工具与设置快速搜索面板"),
                        new HelpKeyValueItem("Ctrl + B", "窄窗内暂显工具名与搜索；工作区展开或收起右栏图标文字"),
                        new HelpKeyValueItem("Ctrl + 1 / 2 / 3 / 4 / 5", "返回 AI 窄窗 / 文版提取 / 流水码 / 包装校验 / 包装刀线"),
                        new HelpKeyValueItem("Ctrl + T", "新建当前工具或选择工具的独立任务标签"),
                        new HelpKeyValueItem("Ctrl + W", "关闭当前活动任务标签"),
                        new HelpKeyValueItem("Ctrl + ,", "打开独立设置窗口"),
                        new HelpKeyValueItem("中键点击右栏图标", "新开该工具的独立任务标签")
                    ),
                    HelpExampleCard.CreateShortcuts(
                        "画布与工具内操作",
                        new HelpKeyValueItem("H / K / L", "文版提取：平移 / 原页框选键位 / 原页框选 Logo"),
                        new HelpKeyValueItem("Ctrl + Z", "撤销当前页上一步删除操作"),
                        new HelpKeyValueItem("← / →", "包装校验：上一处 / 下一处差异局部同步切换"),
                        new HelpKeyValueItem("Esc", "退出当前绘图工具、返回整页视图或关闭设置/弹窗"),
                        new HelpKeyValueItem("Delete", "从文版提取队列移除选中文件")
                    )
                },
                Note = "独立设置窗口内的「通用 → 快捷键」也提供完整总览；外部插件不得占用以上宿主保留快捷键。",
                DetailSections = new List<HelpDetailSection>
                {
                    new HelpDetailSection(
                        "鼠标交互补充",
                        "画布滚轮以光标为中心缩放（流水码支持 25%–800% 滚轮直缩），放大后左键或中键拖动平移，双击画布快速复位至适应窗口。",
                        "标签栏中键单击可快速关闭对应标签；左键拖拽标签可自由调整顺序。"
                    )
                },
                RelatedTopicIds = new List<string> { TopicTabsSplit, TopicQuickStart }
            });
        }
    }
}
