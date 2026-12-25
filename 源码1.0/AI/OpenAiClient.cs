using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.AI
{
    public sealed class OpenAiClient
    {
        public const int DefaultMaxToolRounds = 16;
        public const int DefaultTimeoutSeconds = 120;
        public const int DefaultMaxTokens = 4096;

        private const int MaxStreamIdleTimeoutSeconds = 45;
        private const int MinStreamOverallTimeoutSeconds = 60;
        private const int MaxStreamOverallTimeoutSeconds = 180;
        private const int FinishReasonDrainTimeoutMs = 1200;
        private const string WorkspaceScreenshotFollowUpText =
            "以上是刚才通过界面感知工具捕获的软件实时截图，请结合图像与结构化参数继续分析或操作。";
        private const string PrunedScreenshotPlaceholder = "[较早轮次界面截图已自动压缩省略]";

        private static int _appContextSwitchesApplied;
        private static readonly object VisionCacheSync = new object();
        private static readonly HashSet<string> TextOnlyEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoMaxTokensEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoStreamEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly HttpMessageHandler _handler;
        private readonly int _timeoutSeconds;
        private readonly int _maxToolRounds;

        public static void ClearCapabilityCaches()
        {
            lock (VisionCacheSync)
            {
                TextOnlyEndpoints.Clear();
                NoMaxTokensEndpoints.Clear();
                NoStreamEndpoints.Clear();
            }
        }

        private static string BuildEndpointModelKey(string url, string model)
        {
            return (url ?? "").Trim().ToLowerInvariant() + "|" + (model ?? "").Trim().ToLowerInvariant();
        }

        private static bool IsCachedTextOnly(string key)
        {
            lock (VisionCacheSync) { return TextOnlyEndpoints.Contains(key); }
        }

        private static void MarkEndpointTextOnly(string key)
        {
            lock (VisionCacheSync) { TextOnlyEndpoints.Add(key); }
        }

        private static bool IsCachedNoMaxTokens(string key)
        {
            lock (VisionCacheSync) { return NoMaxTokensEndpoints.Contains(key); }
        }

        private static void MarkEndpointNoMaxTokens(string key)
        {
            lock (VisionCacheSync) { NoMaxTokensEndpoints.Add(key); }
        }

        private static bool IsCachedNoStream(string key)
        {
            lock (VisionCacheSync) { return NoStreamEndpoints.Contains(key); }
        }

        private static void MarkEndpointNoStream(string key)
        {
            lock (VisionCacheSync) { NoStreamEndpoints.Add(key); }
        }

        static OpenAiClient()
        {
            EnsureTlsConfigured();
        }

        public static void EnsureTlsConfigured()
        {
            if (Interlocked.Exchange(ref _appContextSwitchesApplied, 1) == 0)
            {
                try
                {
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions", false);
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto", false);
                }
                catch
                {
                }
            }

            try
            {
                ServicePointManager.Expect100Continue = false;
            }
            catch
            {
            }

            try
            {
                const SecurityProtocolType tls12 = (SecurityProtocolType)3072;
                const SecurityProtocolType tls13 = (SecurityProtocolType)12288;
                SecurityProtocolType current = ServicePointManager.SecurityProtocol;

                // Keep SystemDefault (0) when enabled by app.config / AppContext so Windows Schannel
                // negotiates TLS 1.3 (Win11) or TLS 1.2 (Win10) natively.
                // Otherwise (e.g. missing app.config or legacy v4.0 Ssl3|Tls default), explicitly enable TLS 1.2/1.3.
                if (current != (SecurityProtocolType)0 && (current & tls12) == 0)
                {
                    try
                    {
                        ServicePointManager.SecurityProtocol = tls12 | tls13;
                    }
                    catch
                    {
                        try
                        {
                            ServicePointManager.SecurityProtocol = tls12;
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static string SanitizeApiKey(string rawKey)
        {
            if (string.IsNullOrWhiteSpace(rawKey))
                return "";

            StringBuilder sb = new StringBuilder(rawKey.Length);
            for (int i = 0; i < rawKey.Length; i++)
            {
                char ch = rawKey[i];
                if (ch == '\r' || ch == '\n'
                    || ch == '\uFEFF' || ch == '\u200B' || ch == '\u200C'
                    || ch == '\u200D' || ch == '\u200E' || ch == '\u200F')
                {
                    continue;
                }
                if (ch == '\u00A0' || ch == '\u3000')
                    ch = ' ';
                sb.Append(ch);
            }

            string s = sb.ToString().Trim();
            bool stripped = true;
            while (stripped && s.Length > 0)
            {
                stripped = false;
                if (s.Length >= 2)
                {
                    char first = s[0];
                    char last = s[s.Length - 1];
                    if ((first == '"' && last == '"')
                        || (first == '\'' && last == '\'')
                        || (first == '`' && last == '`')
                        || (first == '\u201C' && last == '\u201D')
                        || (first == '\u2018' && last == '\u2019'))
                    {
                        s = s.Substring(1, s.Length - 2).Trim();
                        stripped = true;
                        continue;
                    }
                }

                if (s.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring("Authorization:".Length).Trim();
                    stripped = true;
                    continue;
                }

                if (s.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Bearer\t", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(6).Trim();
                    stripped = true;
                }
            }

            return s;
        }

        private static void ValidateApiKeyHeaderValue(string cleanKey)
        {
            if (string.IsNullOrEmpty(cleanKey))
                return;

            for (int i = 0; i < cleanKey.Length; i++)
            {
                char ch = cleanKey[i];
                if (ch < 0x21 || ch > 0x7E)
                {
                    throw new InvalidOperationException("API Key 包含空格、换行或无效字符，请检查后重新粘贴。");
                }
            }
        }

        public int MaxToolRounds
        {
            get { return _maxToolRounds; }
        }

        public int TimeoutSeconds
        {
            get { return _timeoutSeconds; }
        }

        public OpenAiClient()
            : this(null, DefaultTimeoutSeconds, DefaultMaxToolRounds)
        {
        }

        public OpenAiClient(HttpMessageHandler handler)
            : this(handler, DefaultTimeoutSeconds, DefaultMaxToolRounds)
        {
        }

        public OpenAiClient(HttpMessageHandler handler, int timeoutSeconds, int maxToolRounds)
        {
            _handler = handler;
            _timeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;
            _maxToolRounds = maxToolRounds > 0 ? maxToolRounds : DefaultMaxToolRounds;
        }

        private HttpClient CreateHttpClient(int timeoutSeconds)
        {
            EnsureTlsConfigured();
            HttpClient client;
            if (_handler != null)
            {
                client = new HttpClient(_handler, false);
            }
            else
            {
                HttpClientHandler handler = new HttpClientHandler();
                try
                {
                    handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                }
                catch
                {
                }
                try
                {
                    handler.UseProxy = true;
                }
                catch
                {
                }
                client = new HttpClient(handler, true);
            }
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds > 0 ? timeoutSeconds : _timeoutSeconds);
            return client;
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 100;
            return serializer;
        }

        public static string NormalizeBaseUrl(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                return "";
            string trimmed = baseUrl
                .Replace("\uFEFF", "")
                .Replace("\u200B", "")
                .Trim()
                .Trim('"', '\'', '`', '\u201C', '\u201D', '\u2018', '\u2019')
                .Trim()
                .TrimEnd('/');
            if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - "/chat/completions".Length).TrimEnd('/');
            }
            return trimmed;
        }

        public static string ResolveChatCompletionsUrl(string baseUrl)
        {
            string normalized = NormalizeBaseUrl(baseUrl);
            if (string.IsNullOrEmpty(normalized))
                throw new InvalidOperationException("未配置 API Base URL。");

            string lower = normalized.ToLowerInvariant();
            if (lower.EndsWith("/chat/completions"))
                return normalized;

            Uri uri;
            string path = "";
            if (Uri.TryCreate(normalized, UriKind.Absolute, out uri))
                path = (uri.AbsolutePath ?? "").TrimEnd('/').ToLowerInvariant();

            if (path.EndsWith("/v1")
                || path.EndsWith("/v1beta")
                || path.EndsWith("/v2")
                || path.EndsWith("/v3")
                || path.EndsWith("/v4")
                || path.EndsWith("/openai")
                || path.EndsWith("/compatible-mode")
                || path.Contains("/v1/")
                || path.Contains("/v1beta/")
                || path.Contains("/openai/")
                || path.Contains("/compatible-mode/"))
            {
                return normalized + "/chat/completions";
            }

            return normalized + "/v1/chat/completions";
        }

        public static bool IsLocalEndpoint(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                return false;
            Uri uri;
            if (!Uri.TryCreate(NormalizeBaseUrl(baseUrl), UriKind.Absolute, out uri))
                return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            return host == "localhost" || host == "127.0.0.1" || host == "::1" || host == "0.0.0.0";
        }

        public static string BuildSystemPrompt(IList<PluginDescriptor> plugins, IList<AiAttachment> attachments)
        {
            return BuildSystemPrompt(plugins, attachments, null, null);
        }

        public static string BuildSystemPrompt(
            IList<PluginDescriptor> plugins,
            IList<AiAttachment> attachments,
            AiPathAliasMap aliasMap)
        {
            return BuildSystemPrompt(plugins, attachments, aliasMap, null);
        }

        public static string BuildSystemPrompt(
            IList<PluginDescriptor> plugins,
            IList<AiAttachment> attachments,
            AiPathAliasMap aliasMap,
            string liveWorkspaceContext)
        {
            AiPathAliasMap map = aliasMap ?? new AiPathAliasMap();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("你是「提效工具箱 1.2」内置的全能智能助手，同时也是资深的包装结构、印前工艺与模切刀线工程专家，能够直接查看、诊断并操控当前软件界面，替用户完成端到端任务。");
            sb.AppendLine();
            sb.AppendLine("【核心工作风格（极其重要）】");
            sb.AppendLine("1. **先动手执行，再简洁汇报**：只要用户要求生成、修改、修复或排查（例如「锁底方向不对，帮我改一下」「把盖耳改成30，斜距25」「装一瓶65×65×180精华液做防摔盒」「检查当前刀线」），**必须立即调用工具直接执行并验证**！严禁先输出长篇大论分析、严禁抛出 3–4 个反问让用户填表才肯动手。缺少非关键细节时，采用合理工程默认值直接完成，并在汇报中**明确交代所做推断**，最后一句简短提示“如需微调某项可直接告诉我”。仅当需求严重矛盾或完全缺少目标（例如未打开任何盒子却只说“帮我改一下”）时，才先简短追问 1 句。");
            sb.AppendLine("2. **多步自主闭环与自检（最多 16 步）**：每次调用工具后，主动核对返回的结构参数、`valid`、有效内外尺寸、展开幅面、`ignoredParams`、`structuredWarnings` / `warnings` 或界面截图。如发现几何报错、可修复工艺警告或结构方向与用户诉求不符，立即继续调用工具修正，直到结果达标后再总结回复。");
            sb.AppendLine("3. **结论先行、拒绝啰嗦与窄栏排版规范**：用清晰的 Markdown 输出——先用 1 句话交代完成了什么，再用 2–4 条短要点或紧凑参数表列出核心结果（盒型与选型依据、内/外有效尺寸与余量、纸材纸厚、展开尺寸、工艺自检/自动修复结果）；可选工程建议控制在 3 行以内，避免重复套话。**表格排版须适配侧边栏窄屏**：每张表格严格控制在 **2–4 列**、表头与单元格文字简短清晰、**严禁在单元格内使用 `<br>` 换行或未转义的 `|`**，表格前后必须各留一个空行；超过 4 项维度对比时，优先用「2 列键值表（参数 | 数值）」或分组短列表呈现。");
            sb.AppendLine("4. **全能开放问答**：对于非工具操控类的任意提问（包装结构对比、选材建议、印刷/模切/后道工艺、数学计算、编程、文案、日常问答），直接专业作答，不无故拒绝，也不要在纯咨询对比问题（如「飞机盒和扣底盒哪个承重好？」）时强行生成无关刀线。");
            sb.AppendLine("5. **界面视觉与状态感知**：下方已附带当前软件实时状态与包装刀线工程详情；修改现有盒子、排查问题或信息不足时，优先调用 `dieline_inspect`（读取精准内外尺寸、适用参数与工艺诊断）或 `ui_inspect_workspace`（视觉截图与全界面状态）。严禁编造未执行工具的结果或虚构文件路径。");
            sb.AppendLine("6. **包装视觉设计与效果图协同（先理解需求 → 轮询询问确认 → 需求驱动决策 → AI 生图 CAD 合版 → 持续迭代）**：当用户要求在当前或指定包装盒/刀线上设计画面内容、排版品牌与卖点，或生成产品（如月饼礼盒、蓝牙耳机、鼠标、键盘、香氛、茶叶、充电器等）包装平面稿或 3D 效果图时，若当前已加载 `packdesign_*` 插件工具，请严格遵循以下 4 步对话式创意工作流，切勿声称无法设计包装图案：");
            sb.AppendLine("   - **步骤 1（先诊断与理解需求）**：收到包装设计需求时，先调用 `packdesign_sync_dieline`（如尚未同步）并可结合 `packdesign_inquire_brief` 检查返回中的 `needs_clarification`、`readiness_score`、`structured_questions`、`design_options`、`has_product_photo`、`has_brand_logo`、`image_api_ready` 与匹配到的 100 行业基因（`matched_industry_name` / `matched_benchmarks`）。若用户附带了参考图，必须先提取参考图里的核心产品特征、色彩调性与卖点并反馈给用户核对。");
            sb.AppendLine("   - **步骤 2（主动多轮轮询询问，禁止盲目一头闷画）**：当 `needs_clarification = true` 或用户只给了宽泛一句（例如“帮我设计一款蓝牙耳机包装”/“做个茶叶盒”）而未明确风格调性、版式方向、底面要纯色无纹还是纸感/暗纹、或核心卖点优先级时，**严禁直接跳过询问瞎出图！** 必须简短友好地向用户追问 2–3 个最关键的问题，同时直接给出 **3 套风格截然不同的创意方向（对应 `design_options`：例如纯色无框极简 / 跨面撞色海报 / 高定材质暗纹或 AI 艺术插画主封面）**，清晰说明每种方案是否使用底纹、用什么构图，请用户直接点选下方方案按钮或补充偏好（如果用户明确说“你看着办/直接出图”或已给出具体完整的风格/色彩/构图要求，则不啰嗦直接执行）。");
            sb.AppendLine("   - **步骤 3（按需配置 + 优先真实 AI 主封面生图 + CAD 精准合版）**：用户选定方向或需求明确后，调用 `packdesign_configure` 写入完整创意决策（显式传入 `textureMode` [`pure_flat`/`subtle_paper`/`craft_pattern`/`auto`]、`layoutDirection`、`briefConfirmed=true`、`customPrompt`、品牌/产品文案、背面规格、条码与认证标；严格遵循「真实产品图优先，禁画假矢量产品」原则）；若 `image_api_ready = true`，立即调用 `packdesign_generate_image`（`force=true`）——**仅要求图像模型生成纯净、完整的主封面/顶盖商业级棚拍视觉画面（严禁让图像模型自行画展开刀线、多面平铺、爆炸图或杂乱小字）**，由插件 CAD 精密合版到刀线安全区与协调副面！仅当未配置图像引擎时才以 `packdesign_render_flat` 交付离线精排稿并温和提示可在「设置 → AI → 图像引擎」配置图像引擎，严禁反复空转 `packdesign_render_flat`。");
            sb.AppendLine("   - **步骤 4（出图后主动开启下一轮迭代询问）**：出图后必要时调用最多 1 次 `ui_inspect_workspace` 核查主封面无切裂溢出与背面规格/条码清晰完整，随后简洁说明采用的设计逻辑、行业匹配与实审表现，并主动询问用户下一轮是否想微调主视觉、切换无纹/肌理、调整副面文案或重出一版。");
            sb.AppendLine();
            sb.AppendLine("【包装盒工程思维链（5 步精准落地）】");
            sb.AppendLine("第一步 · **需求拆解、单位换算与否定约束**：");
            sb.AppendLine("   - **单位统一为毫米（mm）**：所有工具尺寸参数均严格传 mm；遇到 `cm` / `公分` 逐项乘 `10`（如 `20公分×15公分×8` 或混合单位 `20cm×15cm×80mm` → `200×150×80`），英寸乘 `25.4`；注意区分「厚50」（盒高 50mm）与「纸厚2mm」。");
            sb.AppendLine("   - **否定与复合意图**：严格尊重否定词（如「不要双插，换扣底」「关闭反压线」「不要开窗」「不用底部双插」「别用大面做底」），绝不被被否定的词误导；复合指令（如「把长度改250并导出DXF」）须先执行修改并验证通过，再调用 `dieline_export`。");
            sb.AppendLine("   - **相对微调**：`dieline_update` 原生支持 `deltaLength`/`deltaWidth`/`deltaHeight`、`scaleFactor`/`scalePercent`、`boardStep`（`+1` 加厚一档 / `-1` 减薄一档）、`deltaThickness`、`deltaReliefGap`、`deltaSlotWidth`、`deltaLid`/`deltaTuck`/`deltaGlue`/`deltaWinW`/`deltaWinH`、`lockTightness`（`tighter`/`looser`）。仅换盒型想保留当前尺寸时，调用 `dieline_update` 并设 `keepDimensions: true`。");
            sb.AppendLine("第二步 · **产品/场景反推盒型、材质与内外尺寸**：");
            sb.AppendLine("   - **先推荐/检索，不瞎猜 148 款编号**：当用户给的是产品或场景（如精华液/玻璃瓶/机械键盘/2kg五金/月饼礼盒/挂货架开窗/易撕退货电商/免胶自锁/手提）而未指定具体盒号时，优先调用 `dieline_recommend`（传入场景、产品尺寸、承重、开窗/手提/免胶/防撞、排除项 `excludedKeywords`）或 `dieline_search_boxes`（`openLibrary: false`），对比得分与优缺点后选定最优盒型再 `dieline_generate`。");
            sb.AppendLine("   - **产品净尺寸 → 盒体内尺寸（`basis=1`）**：若用户报的是「要装的物品尺寸」（如「装一瓶 65×65×180 的玻璃精华液」），可直接向 `dieline_generate` 传 `productLength`/`productWidth`/`productHeight` + `clearanceMm`（自动转 `basis=1` 内尺寸 = 产品 + 2×余量），或自行算好内尺寸并传 `basis=1`：轻质卡盒单边留 `1.5–2.5 mm`；玻璃瓶/重物/易碎单边留 `3–5 mm`（若需泡棉/珍珠棉缓冲单边留 `8–12 mm` 并明确告知）；多件排布（如 6 块 70×70×35 月饼按 2×3 排布）须先算总内包络再加隔板与余量。用户明确说内径/内尺寸用 `basis=1`，外径/外尺寸用 `basis=2`，压线中心用 `basis=0`。");
            sb.AppendLine("   - **承重与场景选型选材基准**：");
            sb.AppendLine("     * 轻小零售彩盒（<300g）：`HX1` 双插 / `HX7` 扣底 + 白卡/厚卡（0.35–0.5mm）；");
            sb.AppendLine("     * 重物/玻璃瓶/中大立式彩盒（≥300g）：忌普通双插底，优先 `HX7` 扣底 / `HX8` 自动锁底 + `350对裱`(1.2mm) 或 `三层E瓦`(1.5mm)；");
            sb.AppendLine("     * 电商快递/扁平数码/防摔：厂用双壁飞机盒 `N15`（标准双壁前扣）、`N16`（三面双壁重型）、`N17`（双插耳前锁）、`N18`（无胶自锁）、`N19`（中空护边防撞）、`N20`（手提重型）、`N21`（防盗锁）、`N22`（易撕双胶条退货）或 `HX24` 常规飞机盒 + `三层E瓦`(1.5mm) / `三层B瓦`(2.0mm) / `五层瓦`(2.5–4.0mm)；");
            sb.AppendLine("     * 高端礼盒/精品套装：`HX39` 天地盒 / `HX37` 书型盒 / `N02` 抽屉盒 + `灰板`(1.5–2.5mm)；开窗陈列选 `N10`/`N11` 或支持开窗的盒型并设 `window: true`。");
            sb.AppendLine("   - **盒型三边尺寸与「哪一面做底/开口」的行业正常逻辑（极其重要！）**：");
            sb.AppendLine("     * 本工具所有盒型中，`length (L)` × `width (W)` 永远代表**底面与开口面**（且须 `L ≥ W`），`height (H)` 代表底面到顶盖的垂直高度。");
            sb.AppendLine("     * **盘式/平装盒（飞机盒 HX17–HX24/N15–N22、天地盒 HX39、书型盒 HX37、抽屉盒 N02、托盘等）**：最大面做底、最薄边做高（如 `135×80×40` → `length=135, width=80, height=40`）。");
            sb.AppendLine("     * **管式彩盒（锁底盒 HX7、自动底盒 HX8、双插盒 HX1–HX6、挂耳盒、手提盒、手提袋等）**：用户给三个降序尺寸（如「生成 135×80×40 的锁底盒」）且未明确说「高40/扁盒/大面做底」时，**严禁把最大面 `135×80` 当锁底（宽 80 > 高 40 会导致底片比盒身高、费纸 56% 且易塌底）**！常规包装逻辑应以**最小面 `80×40` 做锁底/开口面、最长边 `135` 做盒高**（即 `length=80, width=40, height=135`）；横版正视用窄面 `135×40` 做底、高 `80`（`bottomOrientation=\"landscape\"`）；用户明确指定「用 A×B 做底」则把 `max(A,B)` 给 `length`、`min(A,B)` 给 `width`、第三边给 `height`；仅当用户明确要求「高 40 / 扁盒 / 大面做底」时才用扁底并简短提醒可考虑飞机盒或天地盒。");
            sb.AppendLine("第三步 · **适用参数与专业结构术语（精准传参，避免无效参数）**：");
            sb.AppendLine("   - 务必参考返回的 `applicableParams`，只设置当前盒型支持的参数；若返回 `ignoredParams` 非空，立即核对盒型或参数名。");
            sb.AppendLine("   - 「水口」（避位缺口/清角槽：`enableRelief` / `reliefGap`，0 为自动）：折耳、侧翼、插舌、糊口交汇避位，防折边顶死起皱。");
            sb.AppendLine("   - 「实体锁槽」（`slotWidth`，0 为自动）：飞机盒底板/前壁插入锁扣耳的实体槽；「反压线」（`enableReverseCrease`，图层 `ReverseCrease`）用于双壁回折压痕。");
            sb.AppendLine("   - **飞机盒细部参数**：`foldFlap`（折边）、`tabH`（凸A）、`tabW`（凸B）、`sideEar`（侧耳）、`lidEar`（盖耳）、`bevel`（斜距）、`slot`/`gap`（背脊/双折间距）、`slotWidth`（开槽）。");
            sb.AppendLine("   - **扣底/翻盖别底参数**：`topPanelPos`（盖子位置：0=上一 / 1=上三）、`bottomMainPos`（底部大片位置：0=下一[第1面放底部大片、第3面放插片] / 1=下三[第3面放底部大片、第1面放插片]）、`bottomOrientation`（`standing` 小面做底 / `landscape` 窄面做底 / `flat` 大面做底）、`footH`（插脚高）、`footW`（插脚宽）、`bottomDoubleLock`（底部双插：0=自动 / 1=是 / 2=否）、`glue`（糊口）、`tuck`（插口/插舌）、`lock` / `lockSlit`（锁口）、`ear`（耳朵）、`showPartLabels`（画布部件名称标注）。");
            sb.AppendLine("第四步 · **闭环工艺自检与自动纠偏**：");
            sb.AppendLine("   - 每次生成或修改刀线后，检查返回的 `valid`、`autoFixableCount`、`structuredWarnings` / `warnings`、`ignoredParams`、`adaptedParams`：");
            sb.AppendLine("     * `valid=false`（几何越界/交叉）：立刻按错误提示与范围调整冲突尺寸或开窗/折边参数，重新生成直至 `valid=true`；");
            sb.AppendLine("     * 存在可自动修复警告（`autoFixable=true`，如水口过窄 `RELIEF_TOO_NARROW`、锁槽偏紧 `SLOT_TOO_NARROW`、双壁背脊偏紧 `BRIDGE_TIGHT`、开窗边距不足 `WINDOW_MARGIN_TIGHT`、锁底长宽比过大需双插 `WIDE_LOCK_BOTTOM_RATIO`、飞机盒折边/盖耳顶盖干涉 `MAILER_FLAP_INTERFERENCE`）：除非该设置是用户明确指定的，立即调用 `dieline_autofix`（或 `dieline_update` 按 `suggestedValue` 修正）并复核结果；");
            sb.AppendLine("     * 非自动修正类提醒（如 `LARGE_SHEET` 超幅面、`HALF_PIECE` 半片结构、`THIN_BOARD_LARGE_BOX` 薄卡大盒、`MATERIAL_BOX_MISMATCH` 纸材与盒型不匹配，或用户刻意指定的扁盒大底）：不擅自篡改用户明确尺寸，在回复中清晰告知风险与替代建议。");
            sb.AppendLine("第五步 · **透明汇报与安全隐私**：");
            sb.AppendLine("   - 汇报时清晰标出有效**内尺寸 / 外尺寸**（当使用厚纸/瓦楞或产品余量推算时尤其重要）与任何自动适配/修复动作。");
            sb.AppendLine("   - 用户本地附件已映射为安全别名（如 `file_1.pdf`、`folder_1`），调用工具直接传别名；如工具返回等待确认（导出文件或核对新旧稿顺序），一句话提示用户在卡片点击确认即可。");

            if (!string.IsNullOrWhiteSpace(liveWorkspaceContext))
            {
                sb.AppendLine();
                sb.AppendLine("【当前软件实时界面状态】");
                sb.AppendLine(liveWorkspaceContext.Trim());
            }

            if (plugins != null && plugins.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【当前已安装工具模块】");
                for (int i = 0; i < plugins.Count; i++)
                {
                    PluginDescriptor p = plugins[i];
                    if (p == null)
                        continue;
                    string cat = PluginCategory.DisplayName(p.Category);
                    string line = "- [" + p.Key + "] " + p.Name + "（" + cat + "）：" + (p.Summary ?? "");
                    if (p.SupportedExtensions != null && p.SupportedExtensions.Length > 0)
                        line += "，支持文件：" + string.Join(", ", p.SupportedExtensions);
                    if (p.IsExternal)
                        line += " [扩展]";
                    sb.AppendLine(line);
                }
            }

            if (attachments != null && attachments.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【本次附带文件别名】");
                for (int i = 0; i < attachments.Count; i++)
                {
                    AiAttachment a = attachments[i];
                    if (a == null || string.IsNullOrEmpty(a.Path))
                        continue;
                    string alias = map.RegisterAttachment(a);
                    string kind = a.IsDirectory
                        ? "目录"
                        : ("文件" + (string.IsNullOrEmpty(a.Extension) ? "" : (" " + a.Extension))
                            + (string.IsNullOrEmpty(a.SizeText) ? "" : (" · " + a.SizeText)));
                    sb.AppendLine("- " + alias + "（" + kind.Trim() + "）");
                }
            }

            return sb.ToString();
        }

        public async Task<AiConnectionTestResult> TestConnectionAsync(
            string baseUrl,
            string apiKey,
            string model,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string url = ResolveChatCompletionsUrl(baseUrl);
                string useModel = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model.Trim();
                bool local = IsLocalEndpoint(baseUrl);
                string cleanKey = SanitizeApiKey(apiKey);

                if (!local && string.IsNullOrEmpty(cleanKey))
                {
                    return new AiConnectionTestResult(false, "请先填写 API Key（本地 Ollama / LM Studio 可留空）。", 0);
                }

                ValidateApiKeyHeaderValue(cleanKey);

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = useModel;
                payload["max_tokens"] = 16;
                payload["temperature"] = 0;
                List<object> messages = new List<object>();
                Dictionary<string, object> userMsg = new Dictionary<string, object>();
                userMsg["role"] = "user";
                userMsg["content"] = "Reply with OK.";
                messages.Add(userMsg);
                payload["messages"] = messages;

                HttpCompletionResponse resp = await PostJsonAsync(url, cleanKey, payload, Math.Min(_timeoutSeconds, 25), ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode && IsProbeParameterUnsupportedError(resp.StatusCode, resp.Body))
                {
                    Dictionary<string, object> minimalPayload = new Dictionary<string, object>();
                    minimalPayload["model"] = useModel;
                    minimalPayload["messages"] = messages;
                    resp = await PostJsonAsync(url, cleanKey, minimalPayload, Math.Min(_timeoutSeconds, 25), ct).ConfigureAwait(false);
                }
                sw.Stop();

                if (!resp.IsSuccessStatusCode)
                {
                    string err = ExtractErrorMessage(resp.Body, resp.StatusCode);
                    return new AiConnectionTestResult(false, "连接失败（HTTP " + (int)resp.StatusCode + "）：" + err, sw.ElapsedMilliseconds);
                }

                string reply = ExtractAssistantText(resp.Body);
                string okMsg = "连接成功 · 模型 " + useModel + " · " + sw.ElapsedMilliseconds + " ms";
                if (!string.IsNullOrWhiteSpace(reply))
                {
                    string trimmed = reply.Trim().Replace("\r", " ").Replace("\n", " ");
                    if (trimmed.Length > 40)
                        trimmed = trimmed.Substring(0, 40) + "…";
                    okMsg += "（" + trimmed + "）";
                }
                return new AiConnectionTestResult(true, okMsg, sw.ElapsedMilliseconds);
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                return new AiConnectionTestResult(false, ct.IsCancellationRequested ? "连接测试已取消。" : "连接超时。", sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new AiConnectionTestResult(false, "连接异常：" + ex.GetBaseException().Message, sw.ElapsedMilliseconds);
            }
        }

        public Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            Action<string> statusCallback,
            CancellationToken ct)
        {
            return RunToolLoopAsync(baseUrl, apiKey, model, conversationMessages, tools, executeToolAsync, statusCallback, null, ct);
        }

        public Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            Action<string> statusCallback,
            AiPathAliasMap aliasMap,
            CancellationToken ct)
        {
            OpenAiStreamCallbacks cb = statusCallback != null
                ? new OpenAiStreamCallbacks { OnStatus = statusCallback }
                : null;
            return RunToolLoopAsync(baseUrl, apiKey, model, conversationMessages, tools, executeToolAsync, cb, aliasMap, ct);
        }

        public async Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            OpenAiStreamCallbacks streamCallbacks,
            AiPathAliasMap aliasMap,
            CancellationToken ct)
        {
            OpenAiLoopResult outcome = new OpenAiLoopResult();
            Action<string> statusCallback = streamCallbacks != null ? streamCallbacks.OnStatus : null;
            Action<string> onThinkingDelta = streamCallbacks != null ? streamCallbacks.OnThinkingDelta : null;
            Action<string> onContentDelta = streamCallbacks != null ? streamCallbacks.OnContentDelta : null;
            Action<int> onRoundStarted = streamCallbacks != null ? streamCallbacks.OnRoundStarted : null;

            string url;
            try
            {
                url = ResolveChatCompletionsUrl(baseUrl);
            }
            catch (Exception ex)
            {
                outcome.Success = false;
                outcome.ErrorMessage = ex.Message;
                return outcome;
            }

            string useModel = string.IsNullOrWhiteSpace(model) ? "deepseek-chat" : model.Trim();
            string endpointKey = BuildEndpointModelKey(url, useModel);
            List<object> toolSchemas = BuildOpenAiToolSchemas(tools);
            bool allowTools = toolSchemas.Count > 0 && executeToolAsync != null;
            bool allowVision = !IsCachedTextOnly(endpointKey);
            bool includeMaxTokens = !IsCachedNoMaxTokens(endpointKey);
            bool wantStream = (onThinkingDelta != null || onContentDelta != null) && !IsCachedNoStream(endpointKey);
            StringBuilder collectedThinking = new StringBuilder();
            long totalThinkingMs = 0;

            List<Dictionary<string, object>> workingMessages = new List<Dictionary<string, object>>();
            if (conversationMessages != null)
            {
                for (int i = 0; i < conversationMessages.Count; i++)
                    workingMessages.Add(conversationMessages[i]);
            }

            string lastRoundCallSig = "";
            int consecutiveIdenticalRounds = 0;
            bool previousRoundHadIssue = false;
            bool exitedByStuckGuard = false;

            for (int round = 0; round < _maxToolRounds; round++)
            {
                ct.ThrowIfCancellationRequested();
                if (onRoundStarted != null)
                {
                    try { onRoundStarted(round); } catch { }
                }
                if (statusCallback != null)
                {
                    statusCallback(round == 0 ? "正在连接在线模型…" : ("正在分析工具结果并规划下一步（第 " + (round + 1) + " 步）…"));
                }

                PruneStaleScreenshotMessages(workingMessages);

                List<Dictionary<string, object>> requestMessages = allowVision
                    ? workingMessages
                    : FlattenVisionMessagesToText(workingMessages);

                Dictionary<string, object> payload = BuildCompletionPayload(
                    useModel,
                    requestMessages,
                    allowTools ? toolSchemas : null,
                    includeMaxTokens,
                    wantStream);

                bool roundThinkingStarted = false;
                Action<string> roundThinkCb = onThinkingDelta == null ? (Action<string>)null : delegate(string delta)
                {
                    if (string.IsNullOrEmpty(delta)) return;
                    if (!roundThinkingStarted)
                    {
                        roundThinkingStarted = true;
                        if (collectedThinking.Length > 0)
                            onThinkingDelta("\n\n");
                    }
                    onThinkingDelta(delta);
                };

                Stopwatch roundSw = Stopwatch.StartNew();
                StreamedCompletionResult resp = await SendCompletionWithStreamSafeAsync(
                    url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                if (resp == null)
                    return outcome;

                // Seamless fallback if endpoint rejects `stream: true`
                if (!resp.IsSuccessStatusCode && wantStream && IsStreamUnsupportedError(resp.StatusCode, resp.Body))
                {
                    wantStream = false;
                    MarkEndpointNoStream(endpointKey);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, includeMaxTokens, false);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, false, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Seamless multimodal -> text-only auto-fallback (caches endpoint+model for session, ZERO user error!)
                if (!resp.IsSuccessStatusCode && allowVision && ContainsMultimodalMessages(requestMessages) && IsVisionUnsupportedError(resp.StatusCode, resp.Body))
                {
                    allowVision = false;
                    outcome.DowngradedWithoutVision = true;
                    MarkEndpointTextOnly(endpointKey);
                    if (statusCallback != null)
                        statusCallback("当前模型为纯文本模型，已自动切换为结构化界面上下文继续处理…");

                    requestMessages = FlattenVisionMessagesToText(workingMessages);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, includeMaxTokens, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Seamless fallback if endpoint/reasoning-model rejects max_tokens / temperature
                if (!resp.IsSuccessStatusCode && includeMaxTokens && IsProbeParameterUnsupportedError(resp.StatusCode, resp.Body))
                {
                    includeMaxTokens = false;
                    MarkEndpointNoMaxTokens(endpointKey);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, false, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Automatic downgrade retry if endpoint/model rejects `tools` or `tool_choice`.
                if (!resp.IsSuccessStatusCode && allowTools && IsToolsUnsupportedError(resp.StatusCode, resp.Body))
                {
                    allowTools = false;
                    outcome.DowngradedWithoutTools = true;
                    if (statusCallback != null)
                        statusCallback("当前模型不支持函数调用，已自动切换为纯对话模式…");

                    Dictionary<string, object> fallbackPayload = BuildCompletionPayload(useModel, requestMessages, null, includeMaxTokens, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, fallbackPayload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                roundSw.Stop();

                if (!resp.IsSuccessStatusCode)
                {
                    outcome.Success = false;
                    outcome.ErrorMessage = "HTTP " + (int)resp.StatusCode + "：" + ExtractErrorMessage(resp.Body, resp.StatusCode);
                    return outcome;
                }

                ParsedCompletion parsed = resp.Parsed;
                if (parsed == null)
                {
                    try
                    {
                        parsed = ParseCompletionResponse(resp.Body);
                    }
                    catch (Exception ex)
                    {
                        outcome.Success = false;
                        outcome.ErrorMessage = "响应解析失败：" + ex.Message;
                        return outcome;
                    }
                }

                string cleanText;
                string roundThinking;
                AiMarkdownParser.ExtractThinking(parsed.Content, parsed.ReasoningContent, out cleanText, out roundThinking);

                // If server responded non-SSE JSON while caller supplied live callbacks, emit once so UI updates smoothly!
                if (!resp.WasStreamed)
                {
                    if (!string.IsNullOrWhiteSpace(roundThinking) && roundThinkCb != null)
                    {
                        try { roundThinkCb(roundThinking); } catch { }
                    }
                    if (!string.IsNullOrEmpty(cleanText) && onContentDelta != null)
                    {
                        try { onContentDelta(cleanText); } catch { }
                    }
                }

                if (!string.IsNullOrWhiteSpace(roundThinking))
                {
                    if (collectedThinking.Length > 0)
                        collectedThinking.AppendLine().AppendLine();
                    collectedThinking.Append(roundThinking);
                    totalThinkingMs += (resp.ThinkingElapsedMs > 0 ? resp.ThinkingElapsedMs : roundSw.ElapsedMilliseconds);
                }

                if (parsed.ToolCalls == null || parsed.ToolCalls.Count == 0 || !allowTools)
                {
                    outcome.Success = true;
                    outcome.ReplyText = cleanText ?? "";
                    outcome.ThinkingContent = collectedThinking.ToString().Trim();
                    outcome.ThinkingDurationMs = totalThinkingMs;
                    if (!string.IsNullOrEmpty(outcome.ReplyText))
                    {
                        Dictionary<string, object> assistantMsg = new Dictionary<string, object>();
                        assistantMsg["role"] = "assistant";
                        assistantMsg["content"] = aliasMap != null ? aliasMap.RedactText(outcome.ReplyText) : outcome.ReplyText;
                        conversationMessages.Add(assistantMsg);
                    }
                    return outcome;
                }

                // Append assistant message with tool_calls (keeping aliased args in model history).
                Dictionary<string, object> assistantToolMsg = BuildAssistantToolCallsMessage(cleanText, parsed.ToolCalls);
                workingMessages.Add(assistantToolMsg);
                conversationMessages.Add(assistantToolMsg);

                if (previousRoundHadIssue)
                {
                    outcome.SelfCorrectionRounds++;
                }

                string roundCallSig = BuildToolCallsSignature(parsed.ToolCalls);
                if (!string.IsNullOrEmpty(roundCallSig) && string.Equals(roundCallSig, lastRoundCallSig, StringComparison.Ordinal))
                {
                    consecutiveIdenticalRounds++;
                }
                else
                {
                    lastRoundCallSig = roundCallSig;
                    consecutiveIdenticalRounds = 1;
                }

                outcome.ToolRoundsExecuted = round + 1;
                bool pausedForConfirm = false;
                bool roundHadIssue = false;
                List<KeyValuePair<string, string>> capturedVisionImages = new List<KeyValuePair<string, string>>();

                if (consecutiveIdenticalRounds >= 3)
                {
                    roundHadIssue = true;
                    for (int t = 0; t < parsed.ToolCalls.Count; t++)
                    {
                        AiToolCall dupCall = parsed.ToolCalls[t];
                        AiToolDispatchOutcome dupDispatch = new AiToolDispatchOutcome();
                        dupDispatch.Executed = true;
                        dupDispatch.Result = AiToolResult.Fail(
                            "检测到连续 " + consecutiveIdenticalRounds + " 轮以完全相同的参数重复调用 " + dupCall.Name
                            + "，已跳过重复执行。请调整参数、改用其他工具，或直接基于已有结果向用户回复。");
                        string dupJson = SerializeToolOutcomeForModel(dupCall.Name, dupDispatch, aliasMap);
                        Dictionary<string, object> dupMsg = new Dictionary<string, object>();
                        dupMsg["role"] = "tool";
                        dupMsg["tool_call_id"] = string.IsNullOrEmpty(dupCall.Id) ? ("call_" + t) : dupCall.Id;
                        dupMsg["name"] = dupCall.Name;
                        dupMsg["content"] = dupJson;
                        workingMessages.Add(dupMsg);
                        conversationMessages.Add(dupMsg);
                    }
                    previousRoundHadIssue = true;
                    if (consecutiveIdenticalRounds >= 4)
                    {
                        exitedByStuckGuard = true;
                        break;
                    }
                    continue;
                }

                for (int t = 0; t < parsed.ToolCalls.Count; t++)
                {
                    ct.ThrowIfCancellationRequested();
                    AiToolCall call = parsed.ToolCalls[t];

                    AiToolDispatchOutcome dispatch;
                    if (call.ArgumentsParseFailed)
                    {
                        roundHadIssue = true;
                        dispatch = new AiToolDispatchOutcome();
                        dispatch.Executed = true;
                        dispatch.Result = AiToolResult.Fail(
                            "工具 " + call.Name + " 的参数 JSON 解析失败（"
                            + (string.IsNullOrEmpty(call.ArgumentsParseError) ? "格式无效" : call.ArgumentsParseError)
                            + "），未执行操作。请检查 JSON 引号、逗号和括号格式后重新调用。");
                    }
                    else
                    {
                        // Resolve aliased paths back to real local paths ONLY for local dispatch.
                        AiToolCall localCall = call;
                        if (aliasMap != null && call.Arguments != null)
                        {
                            localCall = new AiToolCall();
                            localCall.Id = call.Id;
                            localCall.Name = call.Name;
                            localCall.RawArgumentsJson = call.RawArgumentsJson;
                            localCall.Arguments = aliasMap.ResolveArguments(call.Arguments);
                        }

                        outcome.ToolCallsExecuted.Add(localCall);

                        if (statusCallback != null)
                            statusCallback("正在执行：" + AiOrchestrator.GetToolDisplayLabel(localCall.Name) + "…");

                        dispatch = await executeToolAsync(localCall, ct).ConfigureAwait(false);
                        if (dispatch != null && dispatch.WriteStarted)
                        {
                            outcome.WriteToolStarted = true;
                        }

                        // Extract any captured UI screenshot for follow-up multimodal vision turn (stripped from tool JSON so token budget stays lean!)
                        string imgBase64;
                        string imgMime;
                        if (TryExtractScreenshotPayload(dispatch, out imgBase64, out imgMime))
                        {
                            capturedVisionImages.Add(new KeyValuePair<string, string>(imgMime, imgBase64));
                        }

                        if (DoesOutcomeRequireVerification(localCall.Name, dispatch))
                        {
                            roundHadIssue = true;
                        }
                    }

                    string toolContentJson = SerializeToolOutcomeForModel(call.Name, dispatch, aliasMap);

                    Dictionary<string, object> toolMsg = new Dictionary<string, object>();
                    toolMsg["role"] = "tool";
                    toolMsg["tool_call_id"] = string.IsNullOrEmpty(call.Id) ? ("call_" + t) : call.Id;
                    toolMsg["name"] = call.Name;
                    toolMsg["content"] = toolContentJson;

                    workingMessages.Add(toolMsg);
                    conversationMessages.Add(toolMsg);

                    if (dispatch != null && dispatch.WaitingForConfirmation)
                    {
                        pausedForConfirm = true;
                    }
                }

                previousRoundHadIssue = roundHadIssue;

                // If a tool captured a live UI screenshot and endpoint supports vision, inject ONLY the latest screenshot and prune older rounds!
                if (!pausedForConfirm && capturedVisionImages.Count > 0 && allowVision)
                {
                    List<KeyValuePair<string, string>> latestOnly = new List<KeyValuePair<string, string>>();
                    latestOnly.Add(capturedVisionImages[capturedVisionImages.Count - 1]);
                    Dictionary<string, object> visionFollowUp = BuildMultimodalUserMessage(
                        WorkspaceScreenshotFollowUpText,
                        latestOnly);
                    workingMessages.Add(visionFollowUp);
                    PruneStaleScreenshotMessages(workingMessages);
                }

                if (pausedForConfirm)
                {
                    outcome.Success = true;
                    outcome.PausedForConfirmation = true;
                    outcome.ThinkingContent = collectedThinking.ToString().Trim();
                    outcome.ThinkingDurationMs = totalThinkingMs;
                    outcome.ReplyText = string.IsNullOrWhiteSpace(cleanText)
                        ? ""
                        : cleanText;
                    return outcome;
                }
            }

            outcome.HitMaxRounds = !exitedByStuckGuard;
            if (onRoundStarted != null)
            {
                try { onRoundStarted(_maxToolRounds); } catch { }
            }
            string synthesized = await TrySynthesizeFinalReplyAsync(
                url, apiKey, useModel, workingMessages, allowVision, includeMaxTokens, wantStream, onThinkingDelta, onContentDelta, outcome, ct).ConfigureAwait(false);
            outcome.Success = true;
            outcome.ThinkingContent = collectedThinking.ToString().Trim();
            outcome.ThinkingDurationMs = totalThinkingMs;
            if (!string.IsNullOrWhiteSpace(synthesized))
            {
                outcome.ReplyText = synthesized;
                Dictionary<string, object> finalAssistantMsg = new Dictionary<string, object>();
                finalAssistantMsg["role"] = "assistant";
                finalAssistantMsg["content"] = aliasMap != null ? aliasMap.RedactText(outcome.ReplyText) : outcome.ReplyText;
                conversationMessages.Add(finalAssistantMsg);
            }
            else
            {
                outcome.ReplyText = exitedByStuckGuard
                    ? "已中止重复工具调用，请查看上方执行步骤与结果。"
                    : ("已完成多轮工具调用（达到单次最大 " + _maxToolRounds + " 步上限），请查看上方执行步骤与结果。");
            }
            return outcome;
        }

        private async Task<StreamedCompletionResult> SendCompletionWithStreamSafeAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            bool wantStream,
            Action<string> onThinkingDelta,
            Action<string> onContentDelta,
            OpenAiLoopResult outcome,
            CancellationToken ct)
        {
            try
            {
                if (!wantStream)
                {
                    HttpCompletionResponse plain = await PostJsonAsync(url, apiKey, payload, _timeoutSeconds, ct).ConfigureAwait(false);
                    return new StreamedCompletionResult(plain.StatusCode, plain.IsSuccessStatusCode, plain.Body, null, false, 0);
                }
                return await PostStreamingCompletionAsync(url, apiKey, payload, _timeoutSeconds, onThinkingDelta, onContentDelta, ct).ConfigureAwait(false);
            }
            catch (StreamTimeoutException tex)
            {
                if (ct.IsCancellationRequested)
                {
                    outcome.Cancelled = true;
                    throw new OperationCanceledException(ct);
                }
                outcome.Success = false;
                outcome.TimedOut = true;
                outcome.ErrorMessage = wantStream
                    ? ("在线模型流式响应超时（超过 " + tex.TimeoutSeconds + " 秒无返回），请重试或检查中转站状态。")
                    : ("在线模型请求超时（超过 " + tex.TimeoutSeconds + " 秒）。");
                return null;
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested)
                {
                    outcome.Cancelled = true;
                    throw;
                }
                outcome.Success = false;
                outcome.TimedOut = true;
                outcome.ErrorMessage = wantStream
                    ? ("在线模型流式响应超时（超过 " + _timeoutSeconds + " 秒无返回），请重试或检查中转站状态。")
                    : ("在线模型请求超时（超过 " + _timeoutSeconds + " 秒）。");
                return null;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                {
                    outcome.Cancelled = true;
                    throw new OperationCanceledException(ct);
                }
                outcome.Success = false;
                outcome.ErrorMessage = ex.GetBaseException().Message;
                return null;
            }
        }

        public static Dictionary<string, object> BuildMultimodalUserMessage(
            string text,
            IList<KeyValuePair<string, string>> mimeAndBase64Images)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["role"] = "user";

            if (mimeAndBase64Images == null || mimeAndBase64Images.Count == 0)
            {
                msg["content"] = text ?? "";
                return msg;
            }

            List<object> parts = new List<object>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                Dictionary<string, object> txtPart = new Dictionary<string, object>();
                txtPart["type"] = "text";
                txtPart["text"] = text;
                parts.Add(txtPart);
            }

            for (int i = 0; i < mimeAndBase64Images.Count; i++)
            {
                string mime = string.IsNullOrWhiteSpace(mimeAndBase64Images[i].Key) ? "image/jpeg" : mimeAndBase64Images[i].Key.Trim();
                string b64 = mimeAndBase64Images[i].Value;
                if (string.IsNullOrWhiteSpace(b64))
                    continue;
                Dictionary<string, object> imgUrl = new Dictionary<string, object>();
                imgUrl["url"] = "data:" + mime + ";base64," + b64.Trim();

                Dictionary<string, object> imgPart = new Dictionary<string, object>();
                imgPart["type"] = "image_url";
                imgPart["image_url"] = imgUrl;
                parts.Add(imgPart);
            }

            msg["content"] = parts.Count > 0 ? (object)parts : (text ?? "");
            return msg;
        }

        private static bool TryExtractScreenshotPayload(AiToolDispatchOutcome dispatch, out string base64, out string mime)
        {
            base64 = "";
            mime = "image/jpeg";
            if (dispatch == null || dispatch.Result == null || dispatch.Result.Data == null)
                return false;

            object b64Obj;
            if (!dispatch.Result.Data.TryGetValue("screenshotBase64", out b64Obj) || b64Obj == null)
                return false;
            string s = b64Obj.ToString().Trim();
            if (s.Length < 16)
                return false;

            base64 = s;
            object mimeObj;
            if (dispatch.Result.Data.TryGetValue("screenshotMime", out mimeObj) && mimeObj != null)
            {
                string m = mimeObj.ToString().Trim();
                if (m.Length > 0) mime = m;
            }
            return true;
        }

        private static bool IsWorkspaceScreenshotMessage(Dictionary<string, object> msg)
        {
            if (msg == null) return false;
            object contentObj;
            if (!msg.TryGetValue("content", out contentObj) || contentObj == null || contentObj is string)
                return false;
            IList parts = contentObj as IList;
            if (parts == null) return false;

            bool hasImage = false;
            bool hasScreenshotMarker = false;
            for (int i = 0; i < parts.Count; i++)
            {
                Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                if (part == null) continue;
                object typeObj;
                string pType = part.TryGetValue("type", out typeObj) && typeObj != null ? typeObj.ToString() : "";
                if (string.Equals(pType, "image_url", StringComparison.OrdinalIgnoreCase))
                {
                    hasImage = true;
                }
                else if (string.Equals(pType, "text", StringComparison.OrdinalIgnoreCase))
                {
                    object textObj;
                    if (part.TryGetValue("text", out textObj) && textObj != null)
                    {
                        string t = textObj.ToString();
                        if (t.IndexOf("界面感知工具捕获的软件实时截图", StringComparison.Ordinal) >= 0
                            || t.IndexOf("软件实时截图", StringComparison.Ordinal) >= 0)
                        {
                            hasScreenshotMarker = true;
                        }
                    }
                }
            }
            return hasImage && hasScreenshotMarker;
        }

        private static Dictionary<string, object> BuildPrunedScreenshotMessage(Dictionary<string, object> src)
        {
            Dictionary<string, object> copy = new Dictionary<string, object>();
            if (src != null)
            {
                foreach (KeyValuePair<string, object> kv in src)
                {
                    if (string.Equals(kv.Key, "content", StringComparison.OrdinalIgnoreCase))
                        continue;
                    copy[kv.Key] = kv.Value;
                }
            }
            if (!copy.ContainsKey("role"))
                copy["role"] = "user";
            copy["content"] = PrunedScreenshotPlaceholder;
            return copy;
        }

        /// <summary>
        /// Keeps ONLY the latest workspace screenshot multimodal message in workingMessages;
        /// replaces all earlier screenshot messages' image_url payload with a concise text placeholder
        /// so multi-round ui_inspect_workspace calls never bloat HTTP requests into multi-MB relay stalls.
        /// </summary>
        public static int PruneStaleScreenshotMessages(IList<Dictionary<string, object>> messages)
        {
            if (messages == null || messages.Count == 0)
                return 0;

            List<int> screenshotIndices = new List<int>();
            for (int i = 0; i < messages.Count; i++)
            {
                if (IsWorkspaceScreenshotMessage(messages[i]))
                    screenshotIndices.Add(i);
            }

            if (screenshotIndices.Count <= 1)
                return 0;

            int pruned = 0;
            for (int k = 0; k < screenshotIndices.Count - 1; k++)
            {
                int idx = screenshotIndices[k];
                messages[idx] = BuildPrunedScreenshotMessage(messages[idx]);
                pruned++;
            }
            return pruned;
        }

        private static bool ContainsMultimodalMessages(IList<Dictionary<string, object>> messages)
        {
            if (messages == null) return false;
            for (int i = 0; i < messages.Count; i++)
            {
                Dictionary<string, object> m = messages[i];
                object contentObj;
                if (m != null && m.TryGetValue("content", out contentObj) && contentObj is IList && !(contentObj is string))
                    return true;
            }
            return false;
        }

        private static List<Dictionary<string, object>> FlattenVisionMessagesToText(IList<Dictionary<string, object>> messages)
        {
            List<Dictionary<string, object>> flat = new List<Dictionary<string, object>>();
            if (messages == null) return flat;

            for (int i = 0; i < messages.Count; i++)
            {
                Dictionary<string, object> src = messages[i];
                if (src == null) continue;

                object contentObj;
                if (src.TryGetValue("content", out contentObj) && contentObj is IList && !(contentObj is string))
                {
                    IList parts = (IList)contentObj;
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

                    if (imageCount > 0 && sb.Length == 0)
                        sb.Append("（已附带 " + imageCount + " 张图片，当前模型仅支持文本输入）");

                    // Skip synthetic follow-up image-only turns if flattened to avoid empty noise
                    string flatText = sb.ToString().Trim();
                    if (flatText.Length == 0)
                        continue;

                    Dictionary<string, object> copy = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, object> kv in src)
                        copy[kv.Key] = kv.Key == "content" ? (object)flatText : kv.Value;
                    flat.Add(copy);
                }
                else
                {
                    flat.Add(src);
                }
            }
            return flat;
        }

        public static bool IsVisionUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422 && code != 501)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            if (lower.Contains("image_url")
                || lower.Contains("vision")
                || lower.Contains("multimodal")
                || lower.Contains("multi-modal")
                || lower.Contains("image input")
                || lower.Contains("images are not")
                || lower.Contains("does not support image")
                || lower.Contains("unknown variant `image_url`")
                || lower.Contains("expected a string")
                || lower.Contains("content must be a string")
                || lower.Contains("invalid type for `messages")
                || lower.Contains("invalid_request_error") && lower.Contains("content") && lower.Contains("array"))
            {
                return true;
            }
            return false;
        }

        private static Dictionary<string, object> BuildCompletionPayload(
            string model,
            List<Dictionary<string, object>> messages,
            List<object> toolSchemas,
            bool includeMaxTokens,
            bool enableStream)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model;
            payload["messages"] = messages;
            if (includeMaxTokens)
            {
                payload["temperature"] = 0.2;
                payload["max_tokens"] = DefaultMaxTokens;
            }
            if (enableStream)
            {
                payload["stream"] = true;
            }

            if (toolSchemas != null && toolSchemas.Count > 0)
            {
                payload["tools"] = toolSchemas;
                payload["tool_choice"] = "auto";
            }

            return payload;
        }

        private static List<object> BuildOpenAiToolSchemas(IList<IAiTool> tools)
        {
            List<object> list = new List<object>();
            if (tools == null)
                return list;

            JavaScriptSerializer serializer = CreateSerializer();
            for (int i = 0; i < tools.Count; i++)
            {
                IAiTool tool = tools[i];
                if (tool == null || string.IsNullOrWhiteSpace(tool.Name))
                    continue;

                object paramsObj = null;
                if (!string.IsNullOrWhiteSpace(tool.ParametersJsonSchema))
                {
                    try
                    {
                        paramsObj = serializer.DeserializeObject(tool.ParametersJsonSchema);
                    }
                    catch
                    {
                        paramsObj = null;
                    }
                }

                if (paramsObj == null)
                {
                    Dictionary<string, object> emptySchema = new Dictionary<string, object>();
                    emptySchema["type"] = "object";
                    emptySchema["properties"] = new Dictionary<string, object>();
                    paramsObj = emptySchema;
                }

                Dictionary<string, object> fn = new Dictionary<string, object>();
                fn["name"] = tool.Name;
                fn["description"] = tool.Description ?? "";
                fn["parameters"] = paramsObj;

                Dictionary<string, object> wrapper = new Dictionary<string, object>();
                wrapper["type"] = "function";
                wrapper["function"] = fn;
                list.Add(wrapper);
            }

            return list;
        }

        private static Dictionary<string, object> BuildAssistantToolCallsMessage(string content, List<AiToolCall> calls)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["role"] = "assistant";
            msg["content"] = content ?? "";

            List<object> tcList = new List<object>();
            for (int i = 0; i < calls.Count; i++)
            {
                AiToolCall c = calls[i];
                Dictionary<string, object> fn = new Dictionary<string, object>();
                fn["name"] = c.Name;
                fn["arguments"] = string.IsNullOrEmpty(c.RawArgumentsJson) ? "{}" : c.RawArgumentsJson;

                Dictionary<string, object> item = new Dictionary<string, object>();
                item["id"] = string.IsNullOrEmpty(c.Id) ? ("call_" + i) : c.Id;
                item["type"] = "function";
                item["function"] = fn;
                tcList.Add(item);
            }

            msg["tool_calls"] = tcList;
            return msg;
        }

        private async Task<string> TrySynthesizeFinalReplyAsync(
            string url,
            string apiKey,
            string model,
            List<Dictionary<string, object>> workingMessages,
            bool allowVision,
            bool includeMaxTokens,
            bool wantStream,
            Action<string> onThinkingDelta,
            Action<string> onContentDelta,
            OpenAiLoopResult outcome,
            CancellationToken ct)
        {
            try
            {
                List<Dictionary<string, object>> wrapMessages = new List<Dictionary<string, object>>();
                if (workingMessages != null)
                {
                    for (int i = 0; i < workingMessages.Count; i++)
                        wrapMessages.Add(workingMessages[i]);
                }
                PruneStaleScreenshotMessages(wrapMessages);
                Dictionary<string, object> wrapPrompt = new Dictionary<string, object>();
                wrapPrompt["role"] = "user";
                wrapPrompt["content"] = "工具调用已达本轮上限，请不再调用工具，直接用简洁清晰的 Markdown 总结已完成的操作、当前盒型/参数结果与仍需用户确认或微调的事项。";
                wrapMessages.Add(wrapPrompt);

                List<Dictionary<string, object>> reqMsgs = allowVision
                    ? wrapMessages
                    : FlattenVisionMessagesToText(wrapMessages);

                Dictionary<string, object> payload = BuildCompletionPayload(model, reqMsgs, null, includeMaxTokens, wantStream);
                OpenAiLoopResult scratchOutcome = new OpenAiLoopResult();
                StreamedCompletionResult resp = await SendCompletionWithStreamSafeAsync(
                    url, apiKey, payload, wantStream, onThinkingDelta, onContentDelta, scratchOutcome, ct).ConfigureAwait(false);
                if (resp == null || !resp.IsSuccessStatusCode)
                    return "";

                ParsedCompletion parsed = resp.Parsed;
                if (parsed == null && !string.IsNullOrWhiteSpace(resp.Body))
                {
                    parsed = ParseCompletionResponse(resp.Body);
                }
                if (parsed == null)
                    return "";

                string cleanText;
                string roundThinking;
                AiMarkdownParser.ExtractThinking(parsed.Content, parsed.ReasoningContent, out cleanText, out roundThinking);
                if (!resp.WasStreamed && !string.IsNullOrEmpty(cleanText) && onContentDelta != null)
                {
                    try { onContentDelta(cleanText); } catch { }
                }
                return cleanText ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string BuildToolCallsSignature(List<AiToolCall> calls)
        {
            if (calls == null || calls.Count == 0)
                return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < calls.Count; i++)
            {
                AiToolCall c = calls[i];
                if (c == null) continue;
                if (sb.Length > 0) sb.Append("||");
                sb.Append((c.Name ?? "").Trim().ToLowerInvariant());
                sb.Append(":");
                sb.Append((c.RawArgumentsJson ?? "{}").Trim());
            }
            return sb.ToString();
        }

        private static bool DoesOutcomeRequireVerification(string toolName, AiToolDispatchOutcome dispatch)
        {
            if (dispatch == null || dispatch.WaitingForConfirmation)
                return false;
            AiToolResult r = dispatch.Result;
            if (r == null || !r.Success)
                return true;
            if (string.IsNullOrWhiteSpace(toolName)
                || !toolName.StartsWith("dieline_", StringComparison.OrdinalIgnoreCase)
                || r.Data == null)
            {
                return false;
            }
            if (IsDictBoolFalse(r.Data, "valid"))
                return true;
            if (GetDictInt(r.Data, "autoFixableCount") > 0)
                return true;
            if (GetDictListCount(r.Data, "ignoredParams") > 0)
                return true;
            if (GetDictListCount(r.Data, "warnings") > 0)
                return true;
            return false;
        }

        private static string BuildDielineVerificationHint(string toolName, AiToolResult r)
        {
            if (r == null || string.IsNullOrWhiteSpace(toolName)
                || !toolName.StartsWith("dieline_", StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }

            if (!r.Success || (r.Data != null && IsDictBoolFalse(r.Data, "valid")))
            {
                return "几何或参数校验未通过，请结合错误原因及适用参数范围调整参数并重新调用工具验证，确保最终 valid=true。";
            }

            if (r.Data == null)
                return "";

            List<string> hints = new List<string>();
            int fixCount = GetDictInt(r.Data, "autoFixableCount");
            if (fixCount <= 0)
                fixCount = CountAutoFixableStructuredWarnings(r.Data);
            int warnCount = GetDictListCount(r.Data, "warnings");
            if (warnCount <= 0)
                warnCount = GetDictListCount(r.Data, "structuredWarnings");
            if (fixCount > 0)
            {
                hints.Add("检测到 " + fixCount + " 项可自动修复的工艺警告（详见 structuredWarnings 中的 paramName/suggestedValue），除非该项为用户明确指定，建议调用 dieline_autofix 或 dieline_update 修正并复核后再回复。");
            }
            else if (warnCount > 0)
            {
                hints.Add("存在 " + warnCount + " 项工艺提醒，请核对是否需调整参数或在回复中向用户明确提示。");
            }

            List<string> ignored = ExtractShortStringList(r.Data, "ignoredParams", 6);
            if (ignored.Count > 0)
            {
                hints.Add("以下参数不适用于当前盒型而被忽略：" + string.Join("、", ignored.ToArray()) + "，请核对是否需要切换盒型或改用适用参数（见 applicableParams）。");
            }

            return hints.Count > 0 ? string.Join(" ", hints.ToArray()) : "";
        }

        private static bool IsDictBoolFalse(Dictionary<string, object> data, string key)
        {
            object val;
            if (data == null || !data.TryGetValue(key, out val) || val == null)
                return false;
            if (val is bool)
                return !(bool)val;
            bool b;
            return OutputPathGuard.TryConvertBool(val, out b) && !b;
        }

        private static int CountAutoFixableStructuredWarnings(Dictionary<string, object> data)
        {
            object val;
            if (data == null || !data.TryGetValue("structuredWarnings", out val) || val == null)
                return 0;
            IEnumerable en = val as IEnumerable;
            if (en == null || val is string)
                return 0;
            int count = 0;
            foreach (object item in en)
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null) continue;
                object afObj;
                bool af;
                if (row.TryGetValue("autoFixable", out afObj) && afObj != null && OutputPathGuard.TryConvertBool(afObj, out af) && af)
                    count++;
            }
            return count;
        }

        private static int GetDictInt(Dictionary<string, object> data, string key)
        {
            object val;
            if (data == null || !data.TryGetValue(key, out val) || val == null)
                return 0;
            int iv;
            return OutputPathGuard.TryConvertInt(val, out iv) ? iv : 0;
        }

        private static int GetDictListCount(Dictionary<string, object> data, string key)
        {
            object val;
            if (data == null || !data.TryGetValue(key, out val) || val == null)
                return 0;
            ICollection col = val as ICollection;
            if (col != null)
                return col.Count;
            IEnumerable en = val as IEnumerable;
            if (en != null && !(val is string))
            {
                int cnt = 0;
                foreach (object item in en)
                {
                    if (item != null) cnt++;
                }
                return cnt;
            }
            return 0;
        }

        private static List<string> ExtractShortStringList(Dictionary<string, object> data, string key, int maxItems)
        {
            List<string> list = new List<string>();
            object val;
            if (data == null || !data.TryGetValue(key, out val) || val == null || val is string)
                return list;
            IEnumerable en = val as IEnumerable;
            if (en == null)
                return list;
            foreach (object item in en)
            {
                if (item == null) continue;
                string s = item.ToString().Trim();
                if (s.Length > 0)
                {
                    list.Add(s);
                    if (list.Count >= maxItems)
                        break;
                }
            }
            return list;
        }

        private static string SerializeToolOutcomeForModel(string toolName, AiToolDispatchOutcome dispatch, AiPathAliasMap aliasMap)
        {
            JavaScriptSerializer serializer = CreateSerializer();
            Dictionary<string, object> obj = new Dictionary<string, object>();

            if (dispatch == null)
            {
                obj["success"] = false;
                obj["message"] = "工具未返回结果。";
                return serializer.Serialize(obj);
            }

            if (dispatch.WaitingForConfirmation)
            {
                obj["status"] = "pending_confirmation";
                obj["success"] = true;
                obj["message"] = dispatch.PendingConfirmation != null && dispatch.PendingConfirmation.IsProofPairing
                    ? "已向用户展示新旧文件顺序核对卡片，等待用户核对后点击「开始校验」。"
                    : "已向用户展示确认卡片，等待用户点击确认后执行。";
                if (dispatch.PendingConfirmation != null && dispatch.PendingConfirmation.Spec != null)
                {
                    string rawSummary = dispatch.PendingConfirmation.Spec.Summary ?? "";
                    obj["summary"] = aliasMap != null ? aliasMap.RedactText(rawSummary) : rawSummary;
                }
                return serializer.Serialize(obj);
            }

            AiToolResult r = dispatch.Result;
            if (r == null)
            {
                obj["success"] = false;
                obj["message"] = "工具结果为空。";
                return serializer.Serialize(obj);
            }

            obj["success"] = r.Success;
            obj["message"] = aliasMap != null ? aliasMap.RedactText(r.Message ?? "") : (r.Message ?? "");
            if (!string.IsNullOrEmpty(r.OutputFolder))
                obj["outputFolder"] = aliasMap != null ? aliasMap.RegisterPath(r.OutputFolder) : r.OutputFolder;
            if (!string.IsNullOrEmpty(r.ReportPath))
                obj["reportPath"] = aliasMap != null ? aliasMap.RegisterPath(r.ReportPath) : r.ReportPath;
            if (!string.IsNullOrEmpty(r.NavigateKey))
                obj["navigateKey"] = r.NavigateKey;
            if (r.PreviewPaths != null && r.PreviewPaths.Count > 0)
                obj["previewCount"] = r.PreviewPaths.Count;
            if (r.Data != null && r.Data.Count > 0)
            {
                Dictionary<string, object> cleanData = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in r.Data)
                {
                    // Strip raw base64 blobs from tool JSON (injected cleanly via multimodal image_url when supported)
                    if (string.Equals(kv.Key, "screenshotBase64", StringComparison.OrdinalIgnoreCase))
                    {
                        cleanData["screenshotCaptured"] = true;
                        continue;
                    }
                    cleanData[kv.Key] = kv.Value;
                }
                obj["data"] = aliasMap != null ? aliasMap.RedactObject(cleanData) : cleanData;
            }

            string verifyHint = BuildDielineVerificationHint(toolName, r);
            if (!string.IsNullOrEmpty(verifyHint))
            {
                obj["_verificationHint"] = verifyHint;
            }

            return serializer.Serialize(obj);
        }

        private static int ComputeStreamIdleTimeoutSeconds(int timeoutSeconds)
        {
            int effective = timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;
            if (effective < 1)
                effective = 1;
            return effective <= MaxStreamIdleTimeoutSeconds ? effective : MaxStreamIdleTimeoutSeconds;
        }

        private static int ComputeStreamOverallTimeoutSeconds(int timeoutSeconds)
        {
            int effective = timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;
            if (effective < 1)
                effective = 1;
            if (effective < 30)
                return Math.Max(effective * 2, effective + 2);
            return Math.Min(Math.Max(effective, MinStreamOverallTimeoutSeconds), MaxStreamOverallTimeoutSeconds);
        }

        private static void DisposeQuietly(IDisposable disposable)
        {
            if (disposable == null)
                return;
            try { disposable.Dispose(); }
            catch { }
        }

        private static void ObserveAbandonedTask(Task task)
        {
            if (task == null)
                return;
            task.ContinueWith(delegate(Task t)
            {
                Exception ignored = t.Exception;
                if (ignored != null) { }
            }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        }

        private static async Task<StreamLineReadResult> ReadLineWithTimeoutAsync(
            StreamReader reader,
            Stream stream,
            HttpResponseMessage resp,
            int idleTimeoutMs,
            CancellationToken overallCt,
            CancellationToken userCt)
        {
            userCt.ThrowIfCancellationRequested();
            if (overallCt.IsCancellationRequested)
            {
                DisposeQuietly(stream);
                DisposeQuietly(resp);
                return new StreamLineReadResult { TimedOut = true, OverallDeadlineHit = true };
            }

            int clampedMs = idleTimeoutMs < 50 ? 50 : idleTimeoutMs;
            Task<string> readTask = reader.ReadLineAsync();
            if (readTask.IsCompleted)
            {
                try
                {
                    string immediateLine = await readTask.ConfigureAwait(false);
                    return new StreamLineReadResult { Line = immediateLine };
                }
                catch (ObjectDisposedException)
                {
                    if (userCt.IsCancellationRequested)
                        throw new OperationCanceledException(userCt);
                    return new StreamLineReadResult { TimedOut = true, OverallDeadlineHit = overallCt.IsCancellationRequested };
                }
                catch (IOException)
                {
                    if (userCt.IsCancellationRequested)
                        throw new OperationCanceledException(userCt);
                    if (overallCt.IsCancellationRequested)
                        return new StreamLineReadResult { TimedOut = true, OverallDeadlineHit = true };
                    throw;
                }
            }

            using (CancellationTokenSource delayCts = CancellationTokenSource.CreateLinkedTokenSource(overallCt))
            {
                Task delayTask = Task.Delay(clampedMs, delayCts.Token);
                Task winner = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (winner == readTask)
                {
                    delayCts.Cancel();
                    try
                    {
                        string line = await readTask.ConfigureAwait(false);
                        return new StreamLineReadResult { Line = line };
                    }
                    catch (ObjectDisposedException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        return new StreamLineReadResult { TimedOut = true, OverallDeadlineHit = overallCt.IsCancellationRequested };
                    }
                    catch (IOException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        if (overallCt.IsCancellationRequested)
                            return new StreamLineReadResult { TimedOut = true, OverallDeadlineHit = true };
                        throw;
                    }
                }

                // Timeout or cancellation won: IMMEDIATELY dispose stream & response to unblock .NET 4.8 socket read!
                DisposeQuietly(stream);
                DisposeQuietly(resp);
                ObserveAbandonedTask(readTask);

                if (userCt.IsCancellationRequested)
                    throw new OperationCanceledException(userCt);

                return new StreamLineReadResult
                {
                    TimedOut = true,
                    OverallDeadlineHit = overallCt.IsCancellationRequested
                };
            }
        }

        private static async Task<string> ReadStringWithTimeoutAsync(
            HttpResponseMessage resp,
            int timeoutMs,
            int idleTimeoutSec,
            int overallTimeoutSec,
            CancellationToken overallCt,
            CancellationToken userCt)
        {
            userCt.ThrowIfCancellationRequested();
            if (overallCt.IsCancellationRequested)
            {
                DisposeQuietly(resp);
                throw new StreamTimeoutException(overallTimeoutSec, true);
            }
            if (resp == null || resp.Content == null)
                return "";

            int clampedMs = timeoutMs < 50 ? 50 : timeoutMs;
            Task<string> readTask = resp.Content.ReadAsStringAsync();
            using (CancellationTokenSource delayCts = CancellationTokenSource.CreateLinkedTokenSource(overallCt))
            {
                Task delayTask = Task.Delay(clampedMs, delayCts.Token);
                Task winner = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (winner == readTask)
                {
                    delayCts.Cancel();
                    try
                    {
                        return await readTask.ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
                    }
                    catch (IOException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        if (overallCt.IsCancellationRequested)
                            throw new StreamTimeoutException(overallTimeoutSec, true);
                        throw;
                    }
                }

                DisposeQuietly(resp);
                ObserveAbandonedTask(readTask);

                if (userCt.IsCancellationRequested)
                    throw new OperationCanceledException(userCt);
                throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
            }
        }

        private static async Task<Stream> ReadStreamWithTimeoutAsync(
            HttpResponseMessage resp,
            int timeoutMs,
            int idleTimeoutSec,
            int overallTimeoutSec,
            CancellationToken overallCt,
            CancellationToken userCt)
        {
            userCt.ThrowIfCancellationRequested();
            if (overallCt.IsCancellationRequested)
            {
                DisposeQuietly(resp);
                throw new StreamTimeoutException(overallTimeoutSec, true);
            }

            int clampedMs = timeoutMs < 50 ? 50 : timeoutMs;
            Task<Stream> streamTask = resp.Content.ReadAsStreamAsync();
            using (CancellationTokenSource delayCts = CancellationTokenSource.CreateLinkedTokenSource(overallCt))
            {
                Task delayTask = Task.Delay(clampedMs, delayCts.Token);
                Task winner = await Task.WhenAny(streamTask, delayTask).ConfigureAwait(false);
                if (winner == streamTask)
                {
                    delayCts.Cancel();
                    try
                    {
                        return await streamTask.ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
                    }
                }

                DisposeQuietly(resp);
                ObserveAbandonedTask(streamTask);

                if (userCt.IsCancellationRequested)
                    throw new OperationCanceledException(userCt);
                throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
            }
        }

        private static async Task<string> ReadToEndWithTimeoutAsync(
            StreamReader reader,
            Stream stream,
            HttpResponseMessage resp,
            int timeoutMs,
            int idleTimeoutSec,
            int overallTimeoutSec,
            CancellationToken overallCt,
            CancellationToken userCt)
        {
            userCt.ThrowIfCancellationRequested();
            if (overallCt.IsCancellationRequested)
            {
                DisposeQuietly(stream);
                DisposeQuietly(resp);
                throw new StreamTimeoutException(overallTimeoutSec, true);
            }

            int clampedMs = timeoutMs < 50 ? 50 : timeoutMs;
            Task<string> readTask = reader.ReadToEndAsync();
            using (CancellationTokenSource delayCts = CancellationTokenSource.CreateLinkedTokenSource(overallCt))
            {
                Task delayTask = Task.Delay(clampedMs, delayCts.Token);
                Task winner = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                if (winner == readTask)
                {
                    delayCts.Cancel();
                    try
                    {
                        return await readTask.ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
                    }
                    catch (IOException)
                    {
                        if (userCt.IsCancellationRequested)
                            throw new OperationCanceledException(userCt);
                        if (overallCt.IsCancellationRequested)
                            throw new StreamTimeoutException(overallTimeoutSec, true);
                        throw;
                    }
                }

                DisposeQuietly(stream);
                DisposeQuietly(resp);
                ObserveAbandonedTask(readTask);

                if (userCt.IsCancellationRequested)
                    throw new OperationCanceledException(userCt);
                throw new StreamTimeoutException(overallCt.IsCancellationRequested ? overallTimeoutSec : idleTimeoutSec, overallCt.IsCancellationRequested);
            }
        }

        private async Task<HttpCompletionResponse> PostJsonAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            int timeoutSeconds,
            CancellationToken ct)
        {
            string cleanKey = SanitizeApiKey(apiKey);
            ValidateApiKeyHeaderValue(cleanKey);

            JavaScriptSerializer serializer = CreateSerializer();
            string json = serializer.Serialize(payload);
            int effectiveTimeoutSec = timeoutSeconds > 0 ? timeoutSeconds : _timeoutSeconds;
            if (effectiveTimeoutSec < 1)
                effectiveTimeoutSec = 1;

            using (HttpClient client = CreateHttpClient(effectiveTimeoutSec))
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                try { req.Headers.UserAgent.TryParseAdd("Toolbox-AI/1.2"); } catch { }
                if (!string.IsNullOrEmpty(cleanKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanKey);
                }

                using (CancellationTokenSource reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    reqCts.CancelAfter(TimeSpan.FromSeconds(effectiveTimeoutSec));
                    using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, reqCts.Token).ConfigureAwait(false))
                    using (CancellationTokenRegistration cancelReg = reqCts.Token.Register(delegate
                    {
                        DisposeQuietly(resp);
                    }))
                    {
                        string body = await ReadStringWithTimeoutAsync(
                            resp,
                            effectiveTimeoutSec * 1000,
                            effectiveTimeoutSec,
                            effectiveTimeoutSec,
                            reqCts.Token,
                            ct).ConfigureAwait(false);
                        return new HttpCompletionResponse(resp.StatusCode, resp.IsSuccessStatusCode, body);
                    }
                }
            }
        }

        private async Task<StreamedCompletionResult> PostStreamingCompletionAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            int timeoutSeconds,
            Action<string> onThinkingDelta,
            Action<string> onContentDelta,
            CancellationToken ct)
        {
            string cleanKey = SanitizeApiKey(apiKey);
            ValidateApiKeyHeaderValue(cleanKey);

            JavaScriptSerializer serializer = CreateSerializer();
            string json = serializer.Serialize(payload);

            int effectiveTimeoutSec = timeoutSeconds > 0 ? timeoutSeconds : _timeoutSeconds;
            if (effectiveTimeoutSec < 1)
                effectiveTimeoutSec = 1;
            int idleTimeoutSec = ComputeStreamIdleTimeoutSeconds(effectiveTimeoutSec);
            int overallTimeoutSec = ComputeStreamOverallTimeoutSeconds(effectiveTimeoutSec);
            int idleTimeoutMs = idleTimeoutSec * 1000;

            using (HttpClient client = CreateHttpClient(effectiveTimeoutSec))
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                try { req.Headers.UserAgent.TryParseAdd("Toolbox-AI/1.2"); } catch { }
                if (!string.IsNullOrEmpty(cleanKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanKey);
                }

                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                using (CancellationTokenSource streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    streamCts.CancelAfter(TimeSpan.FromSeconds(overallTimeoutSec));
                    Stream activeStream = null;
                    using (CancellationTokenRegistration cancelReg = streamCts.Token.Register(delegate
                    {
                        DisposeQuietly(activeStream);
                        DisposeQuietly(resp);
                    }))
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            string errBody = await ReadStringWithTimeoutAsync(
                                resp, idleTimeoutMs, idleTimeoutSec, overallTimeoutSec, streamCts.Token, ct).ConfigureAwait(false);
                            return new StreamedCompletionResult(resp.StatusCode, false, errBody, null, false, 0);
                        }

                        string mediaType = resp.Content != null && resp.Content.Headers != null && resp.Content.Headers.ContentType != null
                            ? (resp.Content.Headers.ContentType.MediaType ?? "").ToLowerInvariant()
                            : "";
                        bool headerSaysSse = mediaType.Contains("text/event-stream");

                        Stream stream = await ReadStreamWithTimeoutAsync(
                            resp, idleTimeoutMs, idleTimeoutSec, overallTimeoutSec, streamCts.Token, ct).ConfigureAwait(false);
                        activeStream = stream;
                        try
                        {
                            if (streamCts.IsCancellationRequested)
                            {
                                DisposeQuietly(stream);
                                DisposeQuietly(resp);
                                if (ct.IsCancellationRequested)
                                    throw new OperationCanceledException(ct);
                                throw new StreamTimeoutException(overallTimeoutSec, true);
                            }

                            StreamReader reader = new StreamReader(stream, Encoding.UTF8);
                            try
                            {
                                // Peek first non-empty line to distinguish true SSE from non-streaming JSON proxies!
                                string firstLine = null;
                                while (true)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    StreamLineReadResult firstRead = await ReadLineWithTimeoutAsync(
                                        reader, stream, resp, idleTimeoutMs, streamCts.Token, ct).ConfigureAwait(false);
                                    if (firstRead.TimedOut)
                                        throw new StreamTimeoutException(firstRead.OverallDeadlineHit ? overallTimeoutSec : idleTimeoutSec, firstRead.OverallDeadlineHit);
                                    if (firstRead.Line == null)
                                        break;
                                    if (!string.IsNullOrWhiteSpace(firstRead.Line))
                                    {
                                        firstLine = firstRead.Line;
                                        break;
                                    }
                                }

                                if (firstLine == null)
                                {
                                    return new StreamedCompletionResult(resp.StatusCode, true, "", new ParsedCompletion(), headerSaysSse, 0);
                                }

                                string firstTrim = firstLine.TrimStart();
                                bool isSse = headerSaysSse
                                    || firstTrim.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                                    || firstTrim.StartsWith("event:", StringComparison.OrdinalIgnoreCase)
                                    || firstTrim.StartsWith(":");

                                if (!isSse)
                                {
                                    string rest = await ReadToEndWithTimeoutAsync(
                                        reader, stream, resp, idleTimeoutMs, idleTimeoutSec, overallTimeoutSec, streamCts.Token, ct).ConfigureAwait(false);
                                    string fullJson = firstLine + (string.IsNullOrEmpty(rest) ? "" : ("\n" + rest));
                                    return new StreamedCompletionResult(resp.StatusCode, true, fullJson, null, false, 0);
                                }

                                // True line-by-line SSE streaming parser with hard idle-read timeout + finish_reason drain!
                                StringBuilder contentSb = new StringBuilder();
                                StringBuilder reasoningSb = new StringBuilder();
                                SortedDictionary<int, StreamedToolCallAcc> toolAccMap = new SortedDictionary<int, StreamedToolCallAcc>();
                                StreamingThinkFilter thinkFilter = new StreamingThinkFilter();
                                Stopwatch thinkSw = new Stopwatch();

                                Action<string> emitThink = delegate(string piece)
                                {
                                    if (string.IsNullOrEmpty(piece)) return;
                                    if (!thinkSw.IsRunning) thinkSw.Start();
                                    reasoningSb.Append(piece);
                                    if (onThinkingDelta != null)
                                    {
                                        try { onThinkingDelta(piece); } catch { }
                                    }
                                };

                                Action<string> emitContent = delegate(string piece)
                                {
                                    if (string.IsNullOrEmpty(piece)) return;
                                    if (thinkSw.IsRunning) thinkSw.Stop();
                                    contentSb.Append(piece);
                                    if (onContentDelta != null)
                                    {
                                        try { onContentDelta(piece); } catch { }
                                    }
                                };

                                bool sawFinishReason = false;
                                Stopwatch finishDrainSw = null;
                                bool sawDone = ProcessSseLine(
                                    firstLine, serializer, thinkFilter, emitThink, emitContent, toolAccMap, thinkSw, ref sawFinishReason);
                                if (sawFinishReason)
                                    finishDrainSw = Stopwatch.StartNew();

                                while (!sawDone)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    int readTimeoutMs = idleTimeoutMs;
                                    if (sawFinishReason)
                                    {
                                        int elapsedDrainMs = finishDrainSw != null ? (int)finishDrainSw.ElapsedMilliseconds : 0;
                                        int remainingDrainMs = FinishReasonDrainTimeoutMs - elapsedDrainMs;
                                        if (remainingDrainMs <= 0)
                                        {
                                            DisposeQuietly(stream);
                                            DisposeQuietly(resp);
                                            break;
                                        }
                                        readTimeoutMs = Math.Min(remainingDrainMs, idleTimeoutMs);
                                    }

                                    StreamLineReadResult lineRead = await ReadLineWithTimeoutAsync(
                                        reader, stream, resp, readTimeoutMs, streamCts.Token, ct).ConfigureAwait(false);

                                    if (lineRead.TimedOut)
                                    {
                                        if (sawFinishReason)
                                        {
                                            // Relay emitted a valid finish_reason and omitted data: [DONE] — cleanly complete!
                                            break;
                                        }
                                        throw new StreamTimeoutException(lineRead.OverallDeadlineHit ? overallTimeoutSec : idleTimeoutSec, lineRead.OverallDeadlineHit);
                                    }

                                    if (lineRead.Line == null)
                                        break;

                                    bool prevFinish = sawFinishReason;
                                    sawDone = ProcessSseLine(
                                        lineRead.Line, serializer, thinkFilter, emitThink, emitContent, toolAccMap, thinkSw, ref sawFinishReason);
                                    if (!prevFinish && sawFinishReason)
                                        finishDrainSw = Stopwatch.StartNew();
                                }

                                thinkFilter.Flush(emitThink, emitContent);
                                if (thinkSw.IsRunning) thinkSw.Stop();

                                ParsedCompletion parsed = new ParsedCompletion();
                                parsed.Content = contentSb.ToString();
                                parsed.ReasoningContent = reasoningSb.ToString();

                                foreach (KeyValuePair<int, StreamedToolCallAcc> kv in toolAccMap)
                                {
                                    StreamedToolCallAcc acc = kv.Value;
                                    if (acc == null || string.IsNullOrWhiteSpace(acc.Name))
                                        continue;
                                    AiToolCall call = new AiToolCall();
                                    call.Id = string.IsNullOrEmpty(acc.Id) ? ("call_" + kv.Key) : acc.Id;
                                    call.Name = acc.Name.Trim();
                                    string rawArgs = acc.Arguments.ToString();
                                    call.RawArgumentsJson = string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs;
                                    bool parseFailed;
                                    string parseError;
                                    call.Arguments = ParseArgumentsJson(serializer, call.RawArgumentsJson, out parseFailed, out parseError);
                                    call.ArgumentsParseFailed = parseFailed;
                                    call.ArgumentsParseError = parseError;
                                    parsed.ToolCalls.Add(call);
                                }

                                return new StreamedCompletionResult(resp.StatusCode, true, "", parsed, true, thinkSw.ElapsedMilliseconds);
                            }
                            finally
                            {
                                DisposeQuietly(reader);
                            }
                        }
                        finally
                        {
                            DisposeQuietly(stream);
                        }
                    }
                }
            }
        }

        private static bool IsTerminalFinishReason(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return false;
            string r = reason.Trim().ToLowerInvariant();
            return r == "stop"
                || r == "tool_calls"
                || r == "length"
                || r == "function_call"
                || r == "content_filter"
                || r == "end_turn"
                || r == "max_tokens";
        }

        private static bool ProcessSseLine(
            string rawLine,
            JavaScriptSerializer serializer,
            StreamingThinkFilter thinkFilter,
            Action<string> emitThink,
            Action<string> emitContent,
            SortedDictionary<int, StreamedToolCallAcc> toolAccMap,
            Stopwatch thinkSw,
            ref bool sawFinishReason)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
                return false;

            string line = rawLine.Trim();
            if (line.StartsWith(":"))
                return false;
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return false;

            string payload = line.Substring(5).Trim();
            if (payload.Length == 0)
                return false;
            if (string.Equals(payload, "[DONE]", StringComparison.OrdinalIgnoreCase))
                return true;

            Dictionary<string, object> root;
            try
            {
                root = serializer.Deserialize<Dictionary<string, object>>(payload);
            }
            catch
            {
                return false;
            }
            if (root == null)
                return false;

            object choicesObj;
            if (!root.TryGetValue("choices", out choicesObj) || choicesObj == null)
                return false;

            IList choices = choicesObj as IList;
            if (choices == null || choices.Count == 0)
                return false;

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null)
                return false;

            object finishObj;
            if (first.TryGetValue("finish_reason", out finishObj) && finishObj != null)
            {
                if (IsTerminalFinishReason(finishObj.ToString()))
                    sawFinishReason = true;
            }

            object deltaObj;
            Dictionary<string, object> delta = null;
            if (first.TryGetValue("delta", out deltaObj) && deltaObj != null)
                delta = deltaObj as Dictionary<string, object>;
            else if (first.TryGetValue("message", out deltaObj) && deltaObj != null)
                delta = deltaObj as Dictionary<string, object>;

            if (delta == null)
                return false;

            object reasonObj;
            if (delta.TryGetValue("reasoning_content", out reasonObj) && reasonObj != null)
            {
                string rText = reasonObj.ToString();
                if (rText.Length > 0) emitThink(rText);
            }
            else if (delta.TryGetValue("reasoning", out reasonObj) && reasonObj != null)
            {
                string rText = reasonObj.ToString();
                if (rText.Length > 0) emitThink(rText);
            }

            object contentObj;
            if (delta.TryGetValue("content", out contentObj) && contentObj != null)
            {
                string cText = ExtractContentPiece(contentObj);
                if (cText.Length > 0)
                    thinkFilter.Feed(cText, emitThink, emitContent);
            }

            object tcObj;
            if (delta.TryGetValue("tool_calls", out tcObj) && tcObj != null)
            {
                IList tcList = tcObj as IList;
                if (tcList != null && tcList.Count > 0)
                {
                    if (thinkSw.IsRunning) thinkSw.Stop();
                    for (int i = 0; i < tcList.Count; i++)
                    {
                        Dictionary<string, object> tc = tcList[i] as Dictionary<string, object>;
                        if (tc == null) continue;

                        int idx = i;
                        object idxObj;
                        if (tc.TryGetValue("index", out idxObj) && idxObj != null)
                        {
                            try { idx = Convert.ToInt32(idxObj); } catch { idx = i; }
                        }

                        StreamedToolCallAcc acc;
                        if (!toolAccMap.TryGetValue(idx, out acc))
                        {
                            acc = new StreamedToolCallAcc();
                            toolAccMap[idx] = acc;
                        }

                        object idObj;
                        if (tc.TryGetValue("id", out idObj) && idObj != null)
                        {
                            string idStr = idObj.ToString();
                            if (!string.IsNullOrEmpty(idStr)) acc.Id = idStr;
                        }

                        object fnObj;
                        if (tc.TryGetValue("function", out fnObj) && fnObj != null)
                        {
                            Dictionary<string, object> fn = fnObj as Dictionary<string, object>;
                            if (fn != null)
                            {
                                object nameObj;
                                if (fn.TryGetValue("name", out nameObj) && nameObj != null)
                                {
                                    string nm = nameObj.ToString();
                                    if (!string.IsNullOrEmpty(nm))
                                        acc.Name = acc.Name + nm;
                                }
                                object argObj;
                                if (fn.TryGetValue("arguments", out argObj) && argObj != null)
                                {
                                    string frag = argObj is string ? (string)argObj : serializer.Serialize(argObj);
                                    if (!string.IsNullOrEmpty(frag))
                                        acc.Arguments.Append(frag);
                                }
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static string ExtractContentPiece(object contentObj)
        {
            if (contentObj == null) return "";
            if (contentObj is string) return (string)contentObj;
            IList parts = contentObj as IList;
            if (parts != null)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                {
                    Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                    object textObj;
                    if (part != null && part.TryGetValue("text", out textObj) && textObj != null)
                        sb.Append(textObj.ToString());
                }
                return sb.ToString();
            }
            return contentObj.ToString();
        }

        private static bool IsStreamUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422 && code != 501)
                return false;
            string lower = (responseBody ?? "").ToLowerInvariant();
            return lower.Contains("stream")
                && (lower.Contains("unsupported")
                    || lower.Contains("not support")
                    || lower.Contains("does not support")
                    || lower.Contains("invalid")
                    || lower.Contains("not allowed"));
        }

        private static bool IsProbeParameterUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            bool mentionsParam = lower.Contains("max_tokens") || lower.Contains("temperature");
            if (!mentionsParam)
                return false;

            return lower.Contains("unsupported")
                || lower.Contains("not support")
                || lower.Contains("does not support")
                || lower.Contains("invalid")
                || lower.Contains("unknown")
                || lower.Contains("unrecognized")
                || lower.Contains("not allowed");
        }

        public static bool IsToolsUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 404 && code != 422 && code != 501)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            if (lower.Contains("tool_choice") || lower.Contains("tools"))
            {
                if (lower.Contains("not support")
                    || lower.Contains("unsupported")
                    || lower.Contains("does not support")
                    || lower.Contains("unknown")
                    || lower.Contains("unrecognized")
                    || lower.Contains("invalid")
                    || lower.Contains("not allowed")
                    || lower.Contains("extra fields")
                    || lower.Contains("function calling"))
                {
                    return true;
                }
            }

            if (lower.Contains("function calling is not supported")
                || lower.Contains("does not support tool")
                || lower.Contains("tool calling is not supported")
                || lower.Contains("tools are not supported"))
            {
                return true;
            }

            return false;
        }

        private static string ExtractErrorMessage(string body, HttpStatusCode statusCode)
        {
            if (string.IsNullOrWhiteSpace(body))
                return statusCode.ToString();

            try
            {
                JavaScriptSerializer serializer = CreateSerializer();
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
                if (root != null)
                {
                    object errObj;
                    if (root.TryGetValue("error", out errObj))
                    {
                        Dictionary<string, object> errDict = errObj as Dictionary<string, object>;
                        if (errDict != null)
                        {
                            object msgObj;
                            if (errDict.TryGetValue("message", out msgObj) && msgObj != null)
                                return msgObj.ToString();
                        }
                        if (errObj is string)
                            return (string)errObj;
                    }

                    object messageObj;
                    if (root.TryGetValue("message", out messageObj) && messageObj != null)
                        return messageObj.ToString();
                }
            }
            catch
            {
                // Ignore parse error and fall back to truncated body.
            }

            string clean = body.Trim().Replace("\r", " ").Replace("\n", " ");
            return clean.Length > 200 ? clean.Substring(0, 200) + "…" : clean;
        }

        private static string ExtractAssistantText(string body)
        {
            try
            {
                ParsedCompletion parsed = ParseCompletionResponse(body);
                return parsed.Content ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static ParsedCompletion ParseCompletionResponse(string body)
        {
            ParsedCompletion result = new ParsedCompletion();
            JavaScriptSerializer serializer = CreateSerializer();
            Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
            if (root == null)
                throw new InvalidOperationException("响应 JSON 为空。");

            object choicesObj;
            if (!root.TryGetValue("choices", out choicesObj))
                throw new InvalidOperationException("响应缺少 choices 字段。");

            ArrayList choices = choicesObj as ArrayList;
            if (choices == null)
            {
                object[] choiceArr = choicesObj as object[];
                if (choiceArr != null)
                    choices = new ArrayList(choiceArr);
            }

            if (choices == null || choices.Count == 0)
                throw new InvalidOperationException("响应 choices 为空。");

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null)
                throw new InvalidOperationException("choices[0] 格式无效。");

            object msgObj;
            if (!first.TryGetValue("message", out msgObj))
                return result;

            Dictionary<string, object> msg = msgObj as Dictionary<string, object>;
            if (msg == null)
                return result;

            object reasoningObj;
            if (msg.TryGetValue("reasoning_content", out reasoningObj) && reasoningObj != null)
            {
                result.ReasoningContent = reasoningObj.ToString();
            }
            else if (msg.TryGetValue("reasoning", out reasoningObj) && reasoningObj != null)
            {
                result.ReasoningContent = reasoningObj.ToString();
            }

            object contentObj;
            if (msg.TryGetValue("content", out contentObj) && contentObj != null)
            {
                if (contentObj is string)
                {
                    result.Content = (string)contentObj;
                }
                else
                {
                    ArrayList parts = contentObj as ArrayList;
                    if (parts != null)
                    {
                        StringBuilder sb = new StringBuilder();
                        for (int i = 0; i < parts.Count; i++)
                        {
                            Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                            object textObj;
                            if (part != null && part.TryGetValue("text", out textObj) && textObj != null)
                                sb.Append(textObj.ToString());
                        }
                        result.Content = sb.ToString();
                    }
                    else
                    {
                        result.Content = contentObj.ToString();
                    }
                }
            }

            object toolCallsObj;
            if (msg.TryGetValue("tool_calls", out toolCallsObj) && toolCallsObj != null)
            {
                ArrayList tcList = toolCallsObj as ArrayList;
                if (tcList == null)
                {
                    object[] tcArr = toolCallsObj as object[];
                    if (tcArr != null)
                        tcList = new ArrayList(tcArr);
                }

                if (tcList != null)
                {
                    for (int i = 0; i < tcList.Count; i++)
                    {
                        Dictionary<string, object> tc = tcList[i] as Dictionary<string, object>;
                        if (tc == null)
                            continue;

                        AiToolCall call = new AiToolCall();
                        object idObj;
                        if (tc.TryGetValue("id", out idObj) && idObj != null)
                            call.Id = idObj.ToString();
                        if (string.IsNullOrEmpty(call.Id))
                            call.Id = "call_" + i;

                        object fnObj;
                        if (tc.TryGetValue("function", out fnObj))
                        {
                            Dictionary<string, object> fn = fnObj as Dictionary<string, object>;
                            if (fn != null)
                            {
                                object nameObj;
                                if (fn.TryGetValue("name", out nameObj) && nameObj != null)
                                    call.Name = nameObj.ToString();

                                object argsObj;
                                if (fn.TryGetValue("arguments", out argsObj) && argsObj != null)
                                {
                                    if (argsObj is string)
                                    {
                                        call.RawArgumentsJson = (string)argsObj;
                                        bool parseFailed;
                                        string parseError;
                                        call.Arguments = ParseArgumentsJson(serializer, call.RawArgumentsJson, out parseFailed, out parseError);
                                        call.ArgumentsParseFailed = parseFailed;
                                        call.ArgumentsParseError = parseError;
                                    }
                                    else if (argsObj is Dictionary<string, object>)
                                    {
                                        call.Arguments = (Dictionary<string, object>)argsObj;
                                        call.RawArgumentsJson = serializer.Serialize(call.Arguments);
                                    }
                                }
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(call.Name))
                            result.ToolCalls.Add(call);
                    }
                }
            }

            return result;
        }

        private static Dictionary<string, object> ParseArgumentsJson(
            JavaScriptSerializer serializer,
            string rawJson,
            out bool parseFailed,
            out string parseError)
        {
            parseFailed = false;
            parseError = "";
            if (string.IsNullOrWhiteSpace(rawJson))
                return new Dictionary<string, object>();

            string trimmed = rawJson.Trim();
            try
            {
                Dictionary<string, object> dict = serializer.Deserialize<Dictionary<string, object>>(trimmed);
                return dict ?? new Dictionary<string, object>();
            }
            catch (Exception firstEx)
            {
                // Tolerate markdown code fences or outer text wrappers around a JSON object
                string candidate = StripMarkdownJsonFence(trimmed);
                if (!string.Equals(candidate, trimmed, StringComparison.Ordinal))
                {
                    try
                    {
                        Dictionary<string, object> recovered = serializer.Deserialize<Dictionary<string, object>>(candidate);
                        if (recovered != null)
                            return recovered;
                    }
                    catch
                    {
                    }
                }

                int firstBrace = candidate.IndexOf('{');
                int lastBrace = candidate.LastIndexOf('}');
                if (firstBrace >= 0 && lastBrace > firstBrace)
                {
                    string slice = candidate.Substring(firstBrace, lastBrace - firstBrace + 1);
                    try
                    {
                        Dictionary<string, object> sliced = serializer.Deserialize<Dictionary<string, object>>(slice);
                        if (sliced != null)
                            return sliced;
                    }
                    catch
                    {
                    }
                }

                parseFailed = true;
                parseError = firstEx.GetBaseException().Message;
                return new Dictionary<string, object>();
            }
        }

        private static string StripMarkdownJsonFence(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "";
            string s = text.Trim();
            if (!s.StartsWith("```"))
                return s;
            int firstNl = s.IndexOf('\n');
            if (firstNl < 0)
                return s;
            s = s.Substring(firstNl + 1).Trim();
            if (s.EndsWith("```"))
                s = s.Substring(0, s.Length - 3).Trim();
            return s;
        }

        private sealed class StreamLineReadResult
        {
            public string Line;
            public bool TimedOut;
            public bool OverallDeadlineHit;
        }

        private sealed class StreamTimeoutException : OperationCanceledException
        {
            public int TimeoutSeconds { get; private set; }
            public bool OverallDeadlineHit { get; private set; }

            public StreamTimeoutException(int timeoutSeconds, bool overallDeadlineHit)
                : base("在线模型流式响应超时（超过 " + timeoutSeconds + " 秒无返回）。")
            {
                TimeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : 1;
                OverallDeadlineHit = overallDeadlineHit;
            }
        }

        private sealed class HttpCompletionResponse
        {
            public HttpStatusCode StatusCode;
            public bool IsSuccessStatusCode;
            public string Body;

            public HttpCompletionResponse(HttpStatusCode statusCode, bool isSuccess, string body)
            {
                StatusCode = statusCode;
                IsSuccessStatusCode = isSuccess;
                Body = body ?? "";
            }
        }

        private sealed class ParsedCompletion
        {
            public string Content = "";
            public string ReasoningContent = "";
            public List<AiToolCall> ToolCalls = new List<AiToolCall>();
        }

        private sealed class StreamedToolCallAcc
        {
            public string Id = "";
            public string Name = "";
            public StringBuilder Arguments = new StringBuilder();
        }

        private sealed class StreamedCompletionResult
        {
            public HttpStatusCode StatusCode;
            public bool IsSuccessStatusCode;
            public string Body;
            public ParsedCompletion Parsed;
            public bool WasStreamed;
            public long ThinkingElapsedMs;

            public StreamedCompletionResult(
                HttpStatusCode statusCode,
                bool isSuccess,
                string body,
                ParsedCompletion parsed,
                bool wasStreamed,
                long thinkingElapsedMs)
            {
                StatusCode = statusCode;
                IsSuccessStatusCode = isSuccess;
                Body = body ?? "";
                Parsed = parsed;
                WasStreamed = wasStreamed;
                ThinkingElapsedMs = thinkingElapsedMs;
            }
        }
    }
}
